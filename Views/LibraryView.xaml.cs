using System;
using System.Collections.Generic;
using TrayTrigger.Services;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// The Games Library page: the header and toolbar rows, the four view modes, the filter flyout,
/// the selection bar and the undo toast. It inherits the window's <see cref="MainViewModel"/> as
/// its DataContext, so every binding here reads exactly as it did inside MainWindow.
/// <para>
/// Window-level behaviour stays with the window: drag-and-drop anywhere on it, the global key
/// handling and the toasts that float over every page. What the window needs from this page it
/// reaches through the small surface below, rather than through the page's named children.
/// </para>
/// </summary>
public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();

        // Both card menus are shared resources; the card they were opened on is remembered in
        // OnCardContextMenuOpening and its highlight cleared here when the menu goes away.
        ((ContextMenu)FindResource("GameItemContextMenu")).Closed += OnCardContextMenuClosed;
        ((ContextMenu)FindResource("GameBatchContextMenu")).Closed += OnCardContextMenuClosed;
        InitializeTabRow();
        WatchForToolbar();
        // LT/RT in Game Details' side panel go along the strip only while the Showcase is the view on screen.
        ShowcaseRoot.IsVisibleChanged += (_, _) => NoteShowcaseShown();
    }

    private void NoteShowcaseShown()
    {
        if (DataContext is MainViewModel vm) vm.Library.Showcase.IsShown = ShowcaseRoot.IsVisible;
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>True while the filter flyout is open, so the window can leave Escape to it.</summary>
    public bool IsFilterFlyoutOpen => FilterFlyoutControl.IsOpen;

    /// <summary>The filter button and its count badge, for the dev diagnostics that drive them.</summary>
    internal Button LibraryFilterButton => FilterFlyoutControl.Button;
    internal Border LibraryFilterBadge => FilterFlyoutControl.Badge;

    /// <summary>Puts the caret in the library search box and selects what is there (Ctrl+F).</summary>
    public void FocusSearchBox()
    {
        _searchOpen = true;
        UpdateFullScreenToolbar();
        LibraryToolbar.UpdateLayout();
        LibrarySearchBox.FocusBox();
    }

    /// <summary>
    /// The controller opened the search: in Fullscreen mode, TrayTrigger's own keyboard to type in it. In Desktop mode
    /// there is a real one.
    /// </summary>
    internal void OpenSearchKeyboard()
    {
        if (!ViewModel.IsFullScreenLibrary || !IsInSearchBox(Keyboard.FocusedElement as DependencyObject)) return;
        // By the view, not by what is on screen: a search that found nothing has hidden the strip.
        SearchKeyboard.VerticalAlignment = ViewModel.SettingsVM.IsShowcaseView || ViewModel.Library.IsAppsTabSelected ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        SearchKeyboard.Open(LibrarySearchBox);
    }

    /// <summary>The controller leaves that keyboard: what was typed is searched for at once.</summary>
    internal void CloseSearchKeyboard()
    {
        LibrarySearchBox.SearchNow();
        SearchKeyboard.Close();
    }

    // Whether the bar was showing as Search was pressed: pressing it takes focus out of the bar, which may already have hidden it.
    private bool _searchWasOpen, _searchPressNoted;

    private void FullScreenSearch_Pressing(object sender, RoutedEventArgs e)
    {
        // Only a key that presses it: an arrow moving on from it isn't a press.
        if (e is KeyEventArgs key && key.Key is not (Key.Enter or Key.Space)) return;
        _searchWasOpen = LibraryToolbar.IsVisible;
        _searchPressNoted = true;
    }

    // After the click the release makes, if it makes one: a press dragged off the button leaves no note for a later A.
    private void FullScreenSearch_Released(object sender, MouseButtonEventArgs e) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => _searchPressNoted = false);

    /// <summary>Fullscreen mode's Search: opens the search, sort and view bar, and a second press closes it (clearing the search) and goes back to the games.</summary>
    private void FullScreenSearch_Click(object sender, RoutedEventArgs e)
    {
        // The controller's A presses the button with no mouse or key press first: the bar as it is now decides.
        bool close = _searchPressNoted ? _searchWasOpen : IsFullScreenSearchOpen;
        _searchWasOpen = _searchPressNoted = false;
        if (!close)
        {
            FocusSearchBox();
            return;
        }
        CloseFullScreenSearch();
    }

    /// <summary>Fullscreen mode's Showcase has its search, sort and view bar open (it hides there while you don't search).</summary>
    internal bool IsFullScreenSearchOpen =>
        DataContext is MainViewModel { IsFullScreenLibrary: true, SettingsVM.IsShowcaseView: true } && LibraryToolbar.IsVisible;

    /// <summary>Ctrl+F, Search or Y: opens the search; in Fullscreen mode's Showcase, pressed again, closes it as the Search button does.</summary>
    internal void ToggleSearch()
    {
        if (IsFullScreenSearchOpen) CloseFullScreenSearch();
        else FocusSearchBox();
    }

    /// <summary>Closes Fullscreen mode's search bar, clearing the search, and goes back to the games.</summary>
    private void CloseFullScreenSearch()
    {
        _searchOpen = false;
        LibrarySearchBox.SearchNow(); // a word typed just before would come back by itself
        if (!string.IsNullOrEmpty(ViewModel.SearchText)) ViewModel.SearchText = string.Empty;
        UpdateFullScreenToolbar();
        FocusGames();
    }

    // Fullscreen mode's Showcase: the search, sort and view bar was opened (Search, or Y) and is still in use.
    private bool _searchOpen;
    private MainViewModel? _watched;

    /// <summary>
    /// Fullscreen mode's Showcase shows the search, sort and view bar only while you search, so the banner has the screen:
    /// from Search (or Y) until focus leaves the bar with its box empty. Everywhere else the bar always shows.
    /// </summary>
    private void UpdateFullScreenToolbar()
    {
        if (DataContext is not MainViewModel vm) return;
        bool showcase = vm.IsFullScreenLibrary && vm.SettingsVM.IsShowcaseView;
        bool show = !showcase || _searchOpen || !string.IsNullOrEmpty(vm.SearchText) || FilterFlyoutControl.IsOpen;
        LibraryToolbar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        // Lit, as a selected tab is, while the bar is open.
        FullScreenSearchButton.Tag = showcase && show;
    }

    /// <summary>LT/RT moved Game Details' side panel on to another game: it takes focus here, so closing the panel lands on it.</summary>
    private void OnGameFocusRequested(GameCardViewModel game) => FocusGames(game);

    private void WatchForToolbar()
    {
        DataContextChanged += (_, _) =>
        {
            if (_watched != null) { _watched.PropertyChanged -= OnWatchedChanged; _watched.SettingsVM.PropertyChanged -= OnWatchedChanged; _watched.Library.GameFocusRequested -= OnGameFocusRequested; }
            _watched = DataContext as MainViewModel;
            if (_watched != null) { _watched.PropertyChanged += OnWatchedChanged; _watched.SettingsVM.PropertyChanged += OnWatchedChanged; _watched.Library.GameFocusRequested += OnGameFocusRequested; }
            UpdateFullScreenToolbar();
            NoteShowcaseShown();
        };
        // The controller's keyboard goes once the cursor leaves the search box, however it left.
        LibrarySearchBox.IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is false) SearchKeyboard.Close(); };
        LibraryToolbar.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (e.NewValue is false && !FilterFlyoutControl.IsOpen) _searchOpen = false;
            UpdateFullScreenToolbar();
        };
    }

    private void OnWatchedChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsFullScreenLibrary) or nameof(SettingsViewModel.IsShowcaseView) or nameof(MainViewModel.SearchText))
        {
            if (e.PropertyName == nameof(MainViewModel.IsFullScreenLibrary))
            {
                _searchOpen = false;
                SearchKeyboard.Close();
            }
            UpdateFullScreenToolbar();
        }
    }

    /// <summary>Whether focus is in the library search box (its text box or clear button).</summary>
    internal bool IsInSearchBox(DependencyObject? focused) => focused is Visual visual && visual.IsDescendantOf(LibrarySearchBox);

    /// <summary>
    /// Power, in the full-screen Library: its menu under it, on its first item, so the controller's A or Enter sleeps
    /// and the D-pad or arrows move on (as the game menu opens).
    /// </summary>
    private void PowerButton_Click(object sender, RoutedEventArgs e)
    {
        PowerMenu.PlacementTarget = PowerButton;
        PowerMenu.IsOpen = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (PowerMenu.IsOpen && PowerMenu.Items[0] is MenuItem first) first.Focus();
        });
    }

    private void ExitFullScreen_Click(object sender, RoutedEventArgs e) => ViewModel.IsFullScreenLibrary = false;

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        (Window.GetWindow(this) as MainWindow)?.HandleDragOverFromPage(e);
    }

    private void DropZone_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            // As references, not brushes: the drop zone has to keep following a theme switch.
            DropZoneBorder.SetResourceReference(Border.BorderBrushProperty, "BrushAccent");
            DropZoneBorder.SetResourceReference(Border.BackgroundProperty, "BrushAccentWash");
        }
    }

    private void DropZone_DragLeave(object sender, DragEventArgs e)
    {
        DropZoneBorder.SetResourceReference(Border.BorderBrushProperty, "BrushBorder");
        DropZoneBorder.SetResourceReference(Border.BackgroundProperty, "BrushDialogCard");
    }

    private void DropZone_Drop(object sender, DragEventArgs e)
    {
        DropZone_DragLeave(sender, e);
        (Window.GetWindow(this) as MainWindow)?.HandleDropFromPage(e);

        // Drop is a bubbling routed event. Without this, the same drop continues bubbling
        // past this element up to the Window's own separate Drop="Window_Drop" handler,
        // running HandleFileDrop a second time for the one physical drop (which is what
        // produced the "processed the folder twice" symptom).
        e.Handled = true;
    }

    /// <summary>
    /// The category strip only scrolls horizontally (vertical is disabled), but a mouse wheel
    /// by default only ever raises vertical scroll requests - so without this, hovering the
    /// category tabs and scrolling does nothing. Redirects the wheel delta to a horizontal scroll.
    /// </summary>
    private void CategoryScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var scrollViewer = (ScrollViewer)sender;
        scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private static CategoryTabItem? ChipOf(object sender)
        => (sender as MenuItem)?.Parent is ContextMenu { PlacementTarget: FrameworkElement { DataContext: CategoryTabItem tab } } ? tab : null;

    /// <summary>The "All" chip is not a collection: it has no menu.</summary>
    private void CollectionChip_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CategoryTabItem { Name.Length: 0 } }) e.Handled = true;
    }

    private void CollectionRename_Click(object sender, RoutedEventArgs e)
    {
        if (ChipOf(sender) is { } tab) ViewModel.AskRenameCollection(tab.Name);
    }

    private void CollectionDelete_Click(object sender, RoutedEventArgs e)
    {
        if (ChipOf(sender) is { } tab) ViewModel.AskDeleteCollection(tab.Name);
    }

    /// <summary>
    /// An undo toast is held while the pointer is over it or keyboard focus is inside it, and its
    /// 10-second window pauses. Also re-read when the toast shows or hides: a hidden toast can keep
    /// keyboard focus (Undo pressed with Enter), which must not leave the next toast's window paused.
    /// </summary>
    private void OnUndoToastHoldChanged(object sender, System.Windows.Input.MouseEventArgs e) => UpdateUndoToastHold(sender);

    private void OnUndoToastFocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateUndoToastHold(sender);

    private void UpdateUndoToastHold(object sender)
    {
        if (sender is not FrameworkElement toast) return;
        ViewModel.Library.SetUndoToastHeld(toast.IsVisible && (toast.IsMouseOver || toast.IsKeyboardFocusWithin));
    }

    /// <summary>The selection bar's More: the batch right-click menu, opened above the bar.</summary>
    private void SelectionBarMore_Click(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)FindResource("GameBatchContextMenu");
        menu.DataContext = ViewModel;
        ButtonMenu.Open(menu, (FrameworkElement)sender, above: true);
    }

    /// <summary>
    /// Explorer-style right-click on a card: if the card is one of two or more selected cards,
    /// open the batch menu for the whole selection instead of the single-game menu; if it is
    /// not selected, the selection is dropped first and the normal menu opens for that card.
    /// </summary>
    private void OnCardContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not GameCardViewModel card) return;

        // A previous card is cleared first in case a menu closed without raising Closed.
        if (_contextMenuCard != null) _contextMenuCard.IsContextMenuOpen = false;
        _contextMenuCard = null;

        bool batch = card.IsSelected && ViewModel.SelectedCount >= 2;
        if (!batch)
        {
            // Keep the card lit while its menu is open (see GameCardViewModel.IsContextMenuOpen).
            // Not for the batch menu: the selection outline already marks every game it applies
            // to, and zooming the one under the cursor would read as if the menu were about it alone.
            _contextMenuCard = card;
            card.IsContextMenuOpen = true;
            // Edit Game > Performance writes the same records, so the tick is re-read here rather
            // than trusted from the last time this menu was open.
            card.NotifyDlssOverrideChanged();
        }

        if (!card.IsSelected)
        {
            ViewModel.ClearSelection();
            return;
        }
        if (!batch) return;

        e.Handled = true;
        var menu = (ContextMenu)FindResource("GameBatchContextMenu");
        menu.DataContext = ViewModel;
        menu.PlacementTarget = element;
        // The selection bar's More opens the same menu above itself; a right-click opens it at the mouse,
        // and the menu key or Shift+F10 (CursorLeft is -1) under the card.
        menu.Placement = e.CursorLeft < 0 ? PlacementMode.Bottom : PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    /// <summary>The card whose right-click menu is open, if any - see <see cref="OnCardContextMenuOpening"/>.</summary>
    private GameCardViewModel? _contextMenuCard;

    // The game menu is open from the Showcase's ... button, placed by ButtonMenu: put back as a right-click places it once it closes.
    private bool _menuFromShowcaseButton;

    private void OnCardContextMenuClosed(object sender, RoutedEventArgs e)
    {
        if (_menuFromShowcaseButton && sender is ContextMenu closed)
        {
            _menuFromShowcaseButton = false;
            closed.ClearValue(ContextMenu.PlacementProperty);
            closed.ClearValue(ContextMenu.CustomPopupPlacementCallbackProperty);
            closed.ClearValue(ContextMenu.PlacementTargetProperty);
        }
        if (_contextMenuCard == null) return;
        _contextMenuCard.IsContextMenuOpen = false;
        _contextMenuCard = null;
    }

    /// <summary>
    /// Arrow keys, Home, End, Page Up and Page Down move between the cards of the Poster Grid, Extra Large and
    /// Compact Icons views the way File Explorer's icon views do: Left and Right step through the list, carrying
    /// on to the next or previous row; Up and Down go to the card above or below, and Down on the row before a
    /// shorter last row goes to its last card. Only when a card (or its Play button) has focus and no modifier is
    /// held, so the scroll bar and Shift/Ctrl keys keep doing what they did. WPF's own guess at a direction got
    /// stuck at row ends and landed on the Play buttons in Compact Icons.
    /// </summary>
    private void OnCardGridKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)) return;
        if (e.OriginalSource is not DependencyObject source || CardOf(source) is not { } card) return;

        var cards = VisibleCards();
        int index = cards.IndexOf(card);
        if (index < 0) return;
        e.Handled = true;

        int target = CardGridNavigation.Target(e.Key, index, cards.Count, CardsPerRow(cards), RowsPerPage(card));
        if (target == index) return;
        cards[target].Focus();
        cards[target].BringIntoView();
    }

    /// <summary>
    /// A click in the card views puts keyboard focus on a game, so the arrow keys carry on from there: the card clicked
    /// (before its click opens Game Details, so focus comes back to it), or, for a click on the scroll bar or between
    /// cards, the first game in view unless a game already has focus. Ctrl and Shift clicks only select.
    /// </summary>
    private void OnCardScrollerMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        if (CardOf(source) is { } card)
        {
            card.Focus();
            return;
        }
        if (IsGameFocused(Keyboard.FocusedElement as DependencyObject)) return;
        FirstCardInView()?.Focus();
    }

    /// <summary>The first card wholly inside the scroller's view, else the first partly inside it.</summary>
    private Border? FirstCardInView()
    {
        Border? partly = null;
        foreach (var card in VisibleCards())
        {
            var box = card.TransformToAncestor(CardScroller).TransformBounds(new Rect(card.RenderSize));
            if (box.Bottom <= 0 || box.Top >= CardScroller.ViewportHeight) continue;
            if (box.Top >= 0 && box.Bottom <= CardScroller.ViewportHeight) return card;
            partly ??= card;
        }
        return partly;
    }

    /// <summary>
    /// Whether focus is in the rows the controller reaches above the games: the category and collection tabs, and the
    /// search, sort, filter and view bar. Not the header's Add Game, Add Folder and Scan for Games: they open Windows'
    /// own file and folder pickers, which a controller can't work or close.
    /// </summary>
    internal bool IsInTopBar(DependencyObject? focused)
    {
        if (focused is not Visual visual) return false;
        return visual.IsDescendantOf(TabRowHost) || visual.IsDescendantOf(LibraryToolbar);
    }

    /// <summary>
    /// Left or Right along the search, sort and view bar, stopping at its ends; false when <paramref name="from"/> isn't
    /// in it. By place rather than WPF's own idea of the nearest control, which from the wide search box is the
    /// collection tabs in the row above, past Sort and Filters (and leaving the bar can hide it).
    /// </summary>
    internal bool MoveAlongToolbar(UIElement from, bool right)
    {
        if (!from.IsDescendantOf(LibraryToolbar)) return false;
        double Left(UIElement e) => e.TranslatePoint(new Point(0, 0), LibraryToolbar).X;
        double here = Left(from);
        var others = Focusables(LibraryToolbar).Where(e => e != from && !e.IsDescendantOf(from) && !from.IsDescendantOf(e));
        var next = right ? others.Where(e => Left(e) > here).MinBy(Left) : others.Where(e => Left(e) < here).MaxBy(Left);
        next?.Focus();
        return true;

        static IEnumerable<UIElement> Focusables(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } element and (System.Windows.Controls.Primitives.ButtonBase or ComboBox or TextBox))
                    yield return element; // not into it: a ComboBox's own parts aren't stops
                else
                    foreach (var inner in Focusables(child)) yield return inner;
            }
        }
    }

    /// <summary>Focus into the rows above the games: <paramref name="preferred"/> if it is still there and can take it, else the Filters button.</summary>
    internal void FocusTopBar(IInputElement? preferred)
    {
        if (preferred is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } element && IsInTopBar(element) && element.Focus()) return;
        if (FilterFlyoutControl.FilterButton.IsVisible && FilterFlyoutControl.FilterButton.Focus()) return;
        // Fullscreen mode's Showcase hides that bar: the tabs, on the one selected.
        if (SelectedTabButton(CategoryItems) is { } tab) tab.Focus();
        else FullScreenSearchButton.Focus();
    }

    // ---- The Showcase view ----

    /// <summary>A tile of the Showcase strip (a game, or Fullscreen mode's "Show as grid"), scrolled to and made first when it is off screen.</summary>
    private Border? ShowcaseTileAt(int index)
    {
        if (index < 0 || index >= ShowcaseItems.Items.Count) return null;
        if (Made() is { } made) return made;
        ShowcaseItems.UpdateLayout(); // the strip may have just been filled, or just been shown
        if (Made() is { } laidOut) return laidOut;
        if (PanelOf(ShowcaseItems) is not { } panel) return null;
        panel.BringIndexIntoViewPublic(index);
        ShowcaseItems.UpdateLayout();
        return Made();

        Border? Made() =>
            ShowcaseItems.ItemContainerGenerator.ContainerFromIndex(index) is ContentPresenter presenter
            && VisualTreeHelper.GetChildrenCount(presenter) > 0
                ? VisualTreeHelper.GetChild(presenter, 0) as Border : null;

        static VirtualizingPanel? PanelOf(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if ((child as VirtualizingPanel ?? PanelOf(child)) is { } found) return found;
            }
            return null;
        }
    }

    /// <summary>Whether focus is on the Showcase's Play, Game Details or ... button, or the Apps tab's Launch.</summary>
    internal bool IsInShowcaseActions(DependencyObject? focused) =>
        (focused is Visual v && ShowcaseRoot.IsVisible && v.IsDescendantOf(ShowcaseActions)) || AppsShowcase.IsInActions(focused);

    /// <summary>A strip tile took focus: the banner and name follow it.</summary>
    private void OnShowcaseGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is DependencyObject d && CardOf(d) is { DataContext: GameCardViewModel game }) ViewModel.Library.Showcase.Current = game;
    }

    /// <summary>
    /// Along the strip: Left and Right to the next tile, Home and End to its ends; Up to Play. Down stays (the strip is
    /// the bottom of the page). Held arrows run along it, as in the card views.
    /// </summary>
    private void OnShowcaseKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is not (Key.Left or Key.Right or Key.Home or Key.End or Key.Up or Key.Down)) return;
        if (e.OriginalSource is not DependencyObject source || CardOf(source) is not { } tile) return;
        e.Handled = true;
        if (e.Key == Key.Down) return;
        if (e.Key == Key.Up)
        {
            if (ShowcasePlay.IsEnabled) ShowcasePlay.Focus();
            return;
        }
        int index = ShowcaseItems.Items.IndexOf(tile.DataContext);
        if (index < 0) return;
        int last = ShowcaseItems.Items.Count - 1;
        int target = e.Key switch
        {
            Key.Left => Math.Max(0, index - 1),
            Key.Right => Math.Min(last, index + 1),
            Key.Home => 0,
            _ => last,
        };
        if (target == index || ShowcaseTileAt(target) is not { } next) return;
        next.Focus();
        next.BringIntoView();
    }

    /// <summary>Down from Play and the buttons beside it goes back to the game's tile in the strip.</summary>
    private void OnShowcaseActionsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        FocusGames(ViewModel.Library.Showcase.Current);
    }

    /// <summary>
    /// A click on a tile picks that game; a click on the game already picked, or a double-click, opens Game Details.
    /// "Show as grid" opens on its own click. Right-click is the game's menu, as on a card. Ctrl and Shift+click select, as
    /// on a card, and leave the banner on its game; a plain click drops the selection.
    /// </summary>
    private void OnShowcaseMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || CardOf(source) is not { } tile) return;
        if (tile.DataContext is not GameCardViewModel game) return;
        if (ViewModel.Library.SelectFromShowcase(game, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }
        ViewModel.ClearSelection();
        var showcase = ViewModel.Library.Showcase;
        bool wasCurrent = ReferenceEquals(showcase.Current, game);
        tile.Focus();
        showcase.Current = game;
        if (wasCurrent || e.ClickCount >= 2) game.ViewDetailsCommand.Execute(null);
        e.Handled = true;
    }

    /// <summary>The ... beside Play: the game's right-click menu, under the button.</summary>
    private void ShowcaseMore_Click(object sender, RoutedEventArgs e) => OpenShowcaseMenu();

    /// <summary>The current Showcase game's right-click menu, under the ... button (its click, and the controller's Menu there).</summary>
    internal void OpenShowcaseMenu()
    {
        // Fullscreen mode's Apps tab: the picked app's menu, under its ..., as a game's.
        if (AppsRoot.IsVisible)
        {
            AppsShowcase.OpenCurrentMenu();
            return;
        }
        if (ViewModel.Library.Showcase.Current is not { } game || ShowcaseMore.DataContext != game) return;
        // This menu is about the banner's game alone, so a selection doesn't stay outlined behind it.
        ViewModel.ClearSelection();
        var menu = (ContextMenu)FindResource("GameItemContextMenu");
        game.NotifyDlssOverrideChanged();
        // The menu reads its game from what it is placed on: the button, whose DataContext is the game.
        _contextMenuCard = game;
        game.IsContextMenuOpen = true;
        _menuFromShowcaseButton = true;
        ButtonMenu.Open(menu, ShowcaseMore);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (menu.IsOpen && menu.Items.Count > 0 && menu.Items[0] is MenuItem first) first.Focus();
        });
    }

    /// <summary>
    /// The chip's text grew or shrank (Fullscreen mode's bigger text, another game): the chip is measured again round it.
    /// Its box otherwise kept the width it had, and cut the text off at it.
    /// </summary>
    private void OnChipTextSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement { Parent: FrameworkElement chip }) chip.InvalidateMeasure();
    }

    /// <summary>
    /// A short view (a small window, a big text size): the store line and the facts go first, then the name and buttons, so
    /// the strip keeps its room and nothing is cut in half.
    /// </summary>
    private void OnShowcaseSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // The posters take at most two fifths of the height, so the name and Play keep room on a handheld's screen.
        double most = ViewModel.IsFullScreenLibrary ? 246 : 198;
        double tile = Math.Round(Math.Clamp(ShowcaseRoot.ActualHeight * 0.4, 120, most));
        if (ShowcaseItems.Resources["ShowcaseTileHeight"] is not double was || Math.Abs(was - tile) >= 1)
        {
            ShowcaseItems.Resources["ShowcaseTileHeight"] = tile;
            ShowcaseItems.Resources["ShowcaseTileWidth"] = Math.Round(tile * 2 / 3);
            ShowcaseRoot.UpdateLayout();
        }
        double hero = ShowcaseHeroRow.ActualHeight;
        var extras = hero < 190 ? Visibility.Collapsed : Visibility.Visible;
        ShowcaseMeta.Visibility = extras;
        ShowcaseFacts.Visibility = extras;
        ShowcaseInfo.Visibility = hero < 110 ? Visibility.Hidden : Visibility.Visible;
    }

    /// <summary>The selected tab's button in a strip of tabs, or null.</summary>
    private static System.Windows.Controls.Primitives.ButtonBase? SelectedTabButton(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.Primitives.ButtonBase { DataContext: CategoryTabItem { IsSelected: true }, IsVisible: true } button) return button;
            if (SelectedTabButton(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>True when focus is on a game: a card or its Play button, or a Details List row. A tool on the full-screen Apps tab counts: it sits where the games do.</summary>
    internal bool IsGameFocused(DependencyObject? focused)
    {
        if (focused == null) return false;
        if (CardOf(focused) != null || IsToolFocused(focused)) return true;
        return focused is ListBoxItem item && ItemsControl.ItemsControlFromItemContainer(item) == GamesListBox;
    }

    /// <summary>
    /// Puts focus on a game in the view on screen: <paramref name="preferred"/> when it is in the view, else the
    /// selected Details List row (or the first row), or the first card.
    /// </summary>
    internal void FocusGames(GameCardViewModel? preferred = null)
    {
        if (AppsRoot.IsVisible)
        {
            AppsShowcase.FocusCurrent();
            return;
        }
        if (GamesListBox.IsVisible)
        {
            if (GamesListBox.Items.Count == 0) return;
            int index = preferred != null ? GamesListBox.Items.IndexOf(preferred) : -1;
            if (index < 0) index = Math.Max(0, GamesListBox.SelectedIndex);
            GamesListBox.SelectedIndex = index;
            GamesListBox.ScrollIntoView(GamesListBox.Items[index]);
            GamesListBox.UpdateLayout();
            (GamesListBox.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus();
            return;
        }
        if (ShowcaseRoot.IsVisible)
        {
            var target = preferred ?? ViewModel.Library.Showcase.Current;
            if (ShowcaseTileAt(Math.Max(0, target == null ? 0 : ShowcaseItems.Items.IndexOf(target))) is not { } tile) return;
            tile.Focus();
            tile.BringIntoView();
            return;
        }
        if (!CardScroller.IsVisible) return;
        var cards = VisibleCards();
        if (cards.Count == 0) return;
        var card = cards.Find(c => c.DataContext == preferred) ?? cards[0];
        card.Focus();
        card.BringIntoView();
    }

    /// <summary>The controller's X on Fullscreen mode's Apps tab: the picked app starts. False when the tab isn't showing.</summary>
    internal bool LaunchApp()
    {
        if (!AppsRoot.IsVisible) return false;
        AppsShowcase.LaunchCurrent();
        return true;
    }

    /// <summary>True when focus is on a tool of the full-screen Apps tab.</summary>
    internal bool IsToolFocused(DependencyObject? focused) => AppsShowcase.IsTileFocused(focused);

    /// <summary>The game card, or the Apps tab's tool tile, <paramref name="element"/> is in, or null.</summary>
    internal Border? CardOrToolPosterOf(DependencyObject element)
    {
        if (CardOf(element) is { } card) return card;
        return AppsShowcase.IsVisible ? AppsShowcase.TileOf(element) : null;
    }

    private static Border? CardOf(DependencyObject element)
    {
        for (var d = element; d != null && d is not ItemsControl; d = ParentOf(d))
            if (d is Border { Name: "CardBorder" } border) return border;
        return null;
    }

    /// <summary>The element above: a Run or a Hyperlink under the pointer is not a Visual, so it goes up through its text.</summary>
    private static DependencyObject? ParentOf(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    /// <summary>The cards of the view on screen, in the list's order (the WrapPanels don't virtualise, so every card exists).</summary>
    private List<Border> VisibleCards()
    {
        var items = PosterItems.IsVisible ? PosterItems : IconItems;
        var cards = new List<Border>(items.Items.Count);
        for (int i = 0; i < items.Items.Count; i++)
            if (items.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter
                && VisualTreeHelper.GetChildrenCount(presenter) > 0
                && VisualTreeHelper.GetChild(presenter, 0) is Border border)
                cards.Add(border);
        return cards;
    }

    /// <summary>How many cards the WrapPanel fits on its first row.</summary>
    private int CardsPerRow(List<Border> cards)
    {
        double top = cards[0].TranslatePoint(default, CardScroller).Y;
        int perRow = 1;
        while (perRow < cards.Count && Math.Abs(cards[perRow].TranslatePoint(default, CardScroller).Y - top) < 1) perRow++;
        return perRow;
    }

    /// <summary>Whole rows of cards that fit in the scroller, at least one: how far Page Up and Page Down go.</summary>
    private int RowsPerPage(Border card)
    {
        double rowHeight = card.ActualHeight + card.Margin.Top + card.Margin.Bottom;
        return rowHeight > 0 ? Math.Max(1, (int)(CardScroller.ViewportHeight / rowHeight)) : 1;
    }
}
