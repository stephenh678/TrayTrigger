using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TrayTrigger.Models;

namespace TrayTrigger.Views;

/// <summary>
/// The window's search: Smart Search's drawer (<see cref="AskPanel"/>) sliding in from the right (Ctrl+K, or the
/// magnifier in the sidebar), its box at the bottom with the matches from every page above it, grouped by what they
/// are. The two look, open and size the same; only what answers differs. Up and Down pick, Enter or a click chooses, Esc or a
/// click outside closes. It is part of the window rather than a popup, so it can't capture the mouse or be
/// left open over another page, and it shows in screenshots. What is searched, and where a choice goes, is
/// the window's (<see cref="Search"/> and <see cref="Chosen"/>); the matching is <see cref="GlobalSearch"/>.
/// </summary>
public partial class GlobalSearchOverlay : UserControl
{
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(150) };

    /// <summary>The rows are the recent picks (the box was empty when they were listed), which Delete can take off.</summary>
    private bool _recentShown;
    private List<(GlobalHit Hit, Button Row)> _rows = [];
    private int _selected;
    private IInputElement? _previousFocus;
    /// <summary>The filter chip chosen (Games, Tools, Settings, Help): only its results are listed. Null is All.</summary>
    private string? _group;

    internal Func<string, IReadOnlyList<GlobalGroup>>? Search { get; set; }
    /// <summary>The words with a typo fixed, or null when none needed fixing.</summary>
    internal Func<string, string?>? Spell { get; set; }
    /// <summary>Words searched as typed after "Search for …": not fixed again until they change.</summary>
    private string? _asTyped;
    /// <summary>The words the rows on screen were found with: the typo fixed, when it was.</summary>
    private string _searched = string.Empty;
    internal Action<GlobalHit, string>? Chosen { get; set; }
    /// <summary>What the empty box lists: the results chosen last, in a group of their own.</summary>
    internal Func<IReadOnlyList<GlobalGroup>>? Recent { get; set; }
    /// <summary>Forgets what the empty box lists.</summary>
    internal Action? ClearRecent { get; set; }
    /// <summary>A game's or tool's right-click menu was used on this result: kept as a recent choice, as choosing it would.</summary>
    internal Action<GlobalHit>? Acted { get; set; }
    /// <summary>Takes one result off the recent list (its x, or Delete).</summary>
    internal Action<GlobalHit>? Forget { get; set; }
    /// <summary>Where the drawer's width is kept: the one Smart Search uses, so both drawers stay the same width.</summary>
    internal AppSettings? Settings { get; set; }
    /// <summary>Saves the settings after the drawer was resized.</summary>
    internal Action? SaveSettings { get; set; }
    private GlobalHit? _menuHit;

    private readonly SearchDrawer _drawer;

    public GlobalSearchOverlay()
    {
        InitializeComponent();
        _typing.Tick += (_, _) => { _typing.Stop(); Refresh(); };
        Unloaded += (_, _) => _typing.Stop();
        // Many results fill the drawer up to its header; the header, box and keys line keep their room.
        SizeChanged += (_, _) => ResultsScroll.MaxHeight = Math.Max(160, ActualHeight - 20 - 70 - 150);
        SearchDrawer.FillKeys(KeysHint, ("↑↓", "Choose"), ("Enter", "Open"), ("Esc", "Close"));
        _drawer = new SearchDrawer(this, Sheet, SlideIn, Scrim, "Resize Search", () => Settings, () => SaveSettings);
        foreach (string key in new[] { "GameResultMenu", "ToolResultMenu" })
        {
            var menu = (ContextMenu)Resources[key];
            // A command on the menu closes the search first, as choosing a result does: the dialog or page it opens gets the keyboard.
            menu.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler(OnResultMenuClick));
            menu.Closed += (_, _) => { if (IsOpen) Box.Focus(); };
        }
    }

    public bool IsOpen => _drawer.IsOpen;

    /// <summary>Slides the drawer in, the box empty with the cursor in it. One already open is put back to empty with the cursor in it.</summary>
    public void Open()
    {
        if (!IsOpen)
        {
            _previousFocus = Keyboard.FocusedElement;
            _drawer.Open();
        }
        _group = null;
        Box.Text = string.Empty;
        Refresh();
        Dispatcher.BeginInvoke(() =>
        {
            Box.Focus();
            Keyboard.Focus(Box);
        }, DispatcherPriority.Input);
    }

    /// <summary>
    /// Hides the box and gives the cursor back to where it was, or - when that is gone, or the search is
    /// closing because a result took you elsewhere - to the window. The cursor has to be somewhere before
    /// the box collapses: a box that held it and then vanished leaves it nowhere, and with nothing focused
    /// the window gets no key presses, so Ctrl+K would stop working (after a game's details closed, say).
    /// </summary>
    public void Close(bool restoreFocus = true)
    {
        if (!IsOpen) return;
        IInputElement? previous = restoreFocus ? _previousFocus : null;
        _previousFocus = null;
        _drawer.Close(() => { if (previous == null || !previous.Focus()) SearchDrawer.FocusWindow(this); });
        Box.Text = string.Empty;
        // After the text: emptying it starts the typing delay, and nothing is left to list.
        _typing.Stop();
    }

    /// <summary>For dev captures: types a query and lists its matches now.</summary>
    internal void SetQuery(string query)
    {
        Box.Text = query;
        _typing.Stop();
        Refresh();
    }

    /// <summary>
    /// Lists the typed words again, when what search reads has changed under an open search (System's tweaks read). A row
    /// picked with the arrows stays picked, so Enter still opens it.
    /// </summary>
    internal void Requery()
    {
        if (!IsOpen || Box.Text.Length == 0) return;
        GlobalHit? picked = _selected > 0 && _selected < _rows.Count ? _rows[_selected].Hit : null;
        Refresh();
        if (picked != null && _rows.FindIndex(r => r.Hit.Kind == picked.Kind && r.Hit.Title == picked.Title && r.Hit.Detail == picked.Detail) is > 0 and var at)
            Select(at);
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        _typing.Stop();
        _typing.Start();
    }

    private void Refresh()
    {
        ResultsList.Children.Clear();
        _rows = [];
        _selected = 0;

        string query = Box.Text.Trim();
        bool recent = query.Length == 0;
        _recentShown = recent;
        string? spelled = recent || query == _asTyped ? null : Spell?.Invoke(query);
        var groups = recent ? Recent?.Invoke() ?? [] : Search?.Invoke(spelled ?? query) ?? [];
        // The fixed words find nothing: the words as typed, as before.
        if (spelled != null && groups.Count == 0) { spelled = null; groups = Search?.Invoke(query) ?? []; }
        _searched = spelled ?? query;
        // The chips: All, then each section heading, with how many; a chosen one lists only the rows under it.
        List<string> chips = recent ? [] : groups.SelectMany(g => g.Hits.Select(_ => g.Name)).ToList();
        _group = SearchDrawer.FillChips(FilterChips, chips, _group, picked =>
        {
            _group = picked;
            Refresh();
            Box.Focus();
        });
        if (groups.Count == 0)
        {
            Message.Text = recent
                ? "Type to find a game, a tool, a setting or a help topic. Enter opens the top result."
                : $"No matches for “{query}”.";
            Message.Visibility = Visibility.Visible;
            ResultsScroll.Visibility = Visibility.Collapsed;
            return;
        }

        Message.Visibility = Visibility.Collapsed;
        ResultsScroll.Visibility = Visibility.Visible;
        if (spelled != null) ResultsList.Children.Add(SearchDrawer.SpellingNote(spelled, query, () =>
        {
            _asTyped = query;
            Refresh();
            Box.Focus();
        }));
        foreach (var group in groups)
        {
            if (_group != null && group.Name != _group) continue;
            var heading = new TextBlock { Text = group.Name.ToUpperInvariant(), Margin = new Thickness(10, 8, 10, 2), FontWeight = FontWeights.SemiBold };
            heading.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBadge");
            heading.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccentText");
            AutomationProperties.SetName(heading, group.Name);
            ResultsList.Children.Add(heading);
            foreach (var hit in group.Hits)
            {
                var row = BuildRow(hit, recent);
                _rows.Add((hit, row));
                ResultsList.Children.Add(row);
            }
        }
        if (recent) ResultsList.Children.Add(SearchDrawer.ClearRecentButton(() =>
        {
            ClearRecent?.Invoke();
            Refresh();
            Box.Focus();
        }));
        ResultsScroll.ScrollToTop();
        Paint();
    }

    /// <summary>A result as Smart Search draws its lines: the kind's icon, the title, and where it is (and the words found) under it.</summary>
    private Button BuildRow(GlobalHit hit, bool recent = false)
    {
        var glyph = new TextBlock { Text = GlobalSearch.GlyphOf(hit.Kind), Width = 22, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        glyph.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeSubhead");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
        DockPanel.SetDock(glyph, Dock.Left);

        var title = new TextBlock { Text = hit.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0, 0, 0) };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
        var words = new StackPanel();
        words.Children.Add(title);
        string detail = hit.Snippet.Length > 0 ? (hit.Detail.Length > 0 ? $"{hit.Detail} · {hit.Snippet}" : hit.Snippet) : hit.Detail;
        if (detail.Length > 0)
        {
            var under = new TextBlock { Text = detail, Margin = new Thickness(6, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            under.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
            under.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextMuted");
            words.Children.Add(under);
        }

        var content = new DockPanel { LastChildFill = true };
        content.Children.Add(glyph);
        if (recent)
        {
            content.Children.Add(RecentSearches.ForgetButton(hit.Title, () => ForgetRecent(hit)));
        }
        content.Children.Add(words);

        var button = new Button
        {
            Content = content,
            Template = (ControlTemplate)Resources["SearchRowTemplate"],
            Focusable = false,
            Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = System.Windows.Media.Brushes.Transparent,
        };
        AutomationProperties.SetName(button, hit.Detail.Length > 0 ? $"{hit.Title}, {hit.Detail}" : hit.Title);
        button.Click += (_, _) => Choose(hit);
        string? menu = hit.Kind switch
        {
            GlobalHitKind.Game or GlobalHitKind.Note when hit.Target is ViewModels.GameCardViewModel => "GameResultMenu",
            GlobalHitKind.Tool when hit.Target is ViewModels.ToolCardViewModel => "ToolResultMenu",
            _ => null,
        };
        if (menu != null)
        {
            button.DataContext = hit.Target;
            button.ContextMenu = (ContextMenu)Resources[menu];
            button.ContextMenuOpening += (_, _) =>
            {
                _menuHit = hit;
                int index = _rows.FindIndex(r => r.Hit == hit);
                if (index >= 0) { _selected = index; Paint(); }
            };
        }
        return button;
    }

    /// <summary>The row Enter would choose gets the hover wash.</summary>
    private void Paint() => SearchDrawer.Paint(_rows, _selected);

    private void Select(int index)
    {
        if (_rows.Count == 0) return;
        _selected = (index % _rows.Count + _rows.Count) % _rows.Count;
        Paint();
        _rows[_selected].Row.BringIntoView();
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down: Select(_selected + 1); e.Handled = true; break;
            case Key.Up: Select(_selected - 1); e.Handled = true; break;
            case Key.Enter:
                // A key pressed within the typing delay of the last letter: list for what is in the box now.
                if (_typing.IsEnabled) { _typing.Stop(); Refresh(); }
                if (_rows.Count > 0) Choose(_rows[_selected].Hit);
                e.Handled = true;
                break;
            // The empty box's recent list: Delete takes the chosen one off it, as its x does. Only a list on screen: within
            // the typing delay the rows are still the last search's. A held Delete takes off only one.
            case Key.Delete when Box.Text.Trim().Length == 0:
                if (_recentShown && !_typing.IsEnabled && _rows.Count > 0 && !e.IsRepeat) ForgetRecent(_rows[_selected].Hit);
                e.Handled = true;
                break;
            case Key.Escape: Close(); e.Handled = true; break;
        }
    }

    /// <summary>Takes one result off the recent list and lists the rest, the next one chosen.</summary>
    private void ForgetRecent(GlobalHit hit)
    {
        int at = _selected;
        Forget?.Invoke(hit);
        Refresh();
        if (_rows.Count > 0) Select(Math.Min(at, _rows.Count - 1));
        Box.Focus();
    }

    private void OnResultMenuClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem { Command: not null }) return;
        if (_menuHit is { } hit) Acted?.Invoke(hit);
        Close(restoreFocus: false);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnScrimClick(object sender, MouseButtonEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private void Choose(GlobalHit hit)
    {
        // Read first, as closing empties the box. The page marks, or filters by, the words that found the row, not the typo.
        string query = _searched;
        // Closed before the move, so the page that opens gets the keyboard, not this box.
        Close(restoreFocus: false);
        Chosen?.Invoke(hit, query);
    }

    /// <summary>The box takes the cursor again, with what is in it selected (Ctrl+K while it is open).</summary>
    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }
}
