using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// A showcase of tools (<see cref="ToolShowcaseViewModel"/>): Fullscreen mode's Apps tab and the Tools page's Showcase
/// view. The strip moves with the arrow keys and the controller as the game strip does; a right-click, ... or the menu
/// key opens the tool's own menu (App.xaml's ToolItemContextMenu), and A, Enter or a click on the picked tool slides
/// Edit Tool in.
/// </summary>
public partial class ToolShowcaseView : UserControl
{
    public ToolShowcaseView()
    {
        InitializeComponent();
        // LT/RT in Edit Tool moved on: that tool's tile takes focus, so closing the panel lands on it.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ToolShowcaseViewModel was) was.FocusRequested -= OnFocusRequested;
            if (e.NewValue is ToolShowcaseViewModel now) now.FocusRequested += OnFocusRequested;
        };
        // A tile taken out and put back as the strip re-sorts (a tool just opened, in Recently Used order) takes the focus
        // with it: it goes back to the picked tool's tile, unless it went somewhere else.
        Tiles.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if ((bool)e.NewValue) return;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                // Not while the window is in the background (an app just opened): focus would be taken back from it.
                if (IsVisible && Window.GetWindow(this) is { IsActive: true } && Keyboard.FocusedElement is null or Window) FocusCurrent();
            });
        };
    }

    private ToolShowcaseViewModel? ViewModel => DataContext as ToolShowcaseViewModel;

    // The tool whose menu this showcase opened, lit as a card is while its menu is open.
    private ToolCardViewModel? _menuFor;

    /// <summary>The strip's tiles, in order.</summary>
    private List<Border> TileBorders()
    {
        var tiles = new List<Border>(Tiles.Items.Count);
        for (int i = 0; i < Tiles.Items.Count; i++)
            if (Tiles.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter
                && VisualTreeHelper.GetChildrenCount(presenter) > 0
                && VisualTreeHelper.GetChild(presenter, 0) is Border border)
                tiles.Add(border);
        return tiles;
    }

    /// <summary>The tile <paramref name="element"/> is in, or null. A Run under the pointer is not a Visual, so it goes up through its text.</summary>
    internal Border? TileOf(DependencyObject? element)
    {
        for (var d = element; d != null && d != Tiles; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is Border { Name: "ToolTile" } tile) return tile;
        return null;
    }

    /// <summary>Whether focus is on one of the strip's tiles.</summary>
    internal bool IsTileFocused(DependencyObject? focused) => IsVisible && focused is Border { Name: "ToolTile" } tile && tile.IsDescendantOf(Tiles);

    /// <summary>Whether focus is on Launch or ... above the strip.</summary>
    internal bool IsInActions(DependencyObject? focused) => IsVisible && focused is Visual v && v.IsDescendantOf(Actions);

    private void OnFocusRequested()
    {
        if (IsVisible) FocusCurrent();
    }

    /// <summary>Puts focus on the picked tool's tile (the first, when none is picked), and brings it into view.</summary>
    internal bool FocusCurrent()
    {
        UpdateLayout();
        var tiles = TileBorders();
        if (tiles.Count == 0) return false;
        int index = ViewModel?.CurrentTile is { } current ? Math.Max(0, ViewModel.Strip.IndexOf(current)) : 0;
        var tile = tiles[Math.Min(index, tiles.Count - 1)];
        tile.BringIntoView();
        return tile.Focus();
    }

    /// <summary>A result of the window's search: the tool is picked, its tile brought into view and outlined until the next click or key.</summary>
    internal void ShowTool(ToolCardViewModel tool)
    {
        if (ViewModel is not { } vm) return;
        vm.Current = tool;
        Dispatcher.InvokeAsync(() =>
        {
            UpdateLayout();
            if (vm.CurrentTile is not { } tile || Tiles.ItemContainerGenerator.ContainerFromItem(tile) is not ContentPresenter presenter) return;
            presenter.BringIntoView();
            if (VisualTreeHelper.GetChildrenCount(presenter) > 0 && VisualTreeHelper.GetChild(presenter, 0) is FrameworkElement border) FieldHighlight.Show(border);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>A tile took focus: the showcase follows it.</summary>
    private void OnStripGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ViewModel is { } vm && TileOf(e.NewFocus as DependencyObject) is { DataContext: ToolShowcaseTile tile }) vm.Current = tile.Card;
    }

    /// <summary>
    /// Along the strip: Left and Right to the next tile, Home and End to its ends; Up to Launch. Down stays (the strip is
    /// the bottom of the page).
    /// </summary>
    private void OnStripKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || TileOf(source) is not { } tile) return;
        // The menu key (the controller's Menu sends it) and Shift+F10: the tool's menu, as on a game.
        if ((e.Key == Key.Apps && Keyboard.Modifiers == ModifierKeys.None) || (e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)
            || (e.Key == Key.System && e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            e.Handled = true;
            if (tile.DataContext is not ToolShowcaseTile { Card: var tool }) return;
            if (SelectionMenu?.Invoke(tool, tile, false) != true) OpenMenu(tool, tile, atPointer: false);
            return;
        }
        // Enter (A) opens Edit Tool, Ctrl+Enter (X) launches: a game's Enter and Ctrl+Enter.
        if (e.Key == Key.Enter && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control)
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Control) Open(tile);
            else OpenDetails();
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key is not (Key.Left or Key.Right or Key.Home or Key.End or Key.Up or Key.Down)) return;
        e.Handled = true;
        if (e.Key == Key.Down) return;
        if (e.Key == Key.Up)
        {
            if (OpenButton.IsEnabled) OpenButton.Focus();
            return;
        }
        var tiles = TileBorders();
        int index = tiles.IndexOf(tile);
        if (index < 0) return;
        int target = e.Key switch
        {
            Key.Left => Math.Max(0, index - 1),
            Key.Right => Math.Min(tiles.Count - 1, index + 1),
            Key.Home => 0,
            _ => tiles.Count - 1,
        };
        if (target == index) return;
        tiles[target].Focus();
        tiles[target].BringIntoView();
    }

    /// <summary>Down from Launch and ... goes back to the tool's tile in the strip.</summary>
    private void OnActionsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        FocusCurrent();
    }

    /// <summary>
    /// A click on a tile picks that tool; a click on the one already picked, or a double-click, opens Edit Tool, as a
    /// game's opens Game Details. The second click of a double-click lands beside the panel, which leaves it open.
    /// Ctrl and Shift+click select, on the Tools page (<see cref="SelectClick"/>).
    /// </summary>
    private void OnStripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is not { } vm || TileOf(e.OriginalSource as DependencyObject) is not { DataContext: ToolShowcaseTile picked } tile) return;
        e.Handled = true;
        if (SelectClick?.Invoke(picked.Card, Keyboard.Modifiers) == true) return;
        bool wasCurrent = ReferenceEquals(vm.CurrentTile, picked);
        tile.Focus();
        vm.Current = picked.Card;
        if (wasCurrent || e.ClickCount >= 2) OpenDetails();
    }

    /// <summary>Set by the Tools page: a click on a tool with the keys held; true when it selected, so it picks nothing. None on Fullscreen mode's Apps tab.</summary>
    internal Func<ToolCardViewModel, ModifierKeys, bool>? SelectClick { get; set; }

    /// <summary>Set by the Tools page: a right-click (true: at the pointer) or the menu key on a tool; true when the selection's menu opened, for a tool in it.</summary>
    internal Func<ToolCardViewModel, FrameworkElement, bool, bool>? SelectionMenu { get; set; }

    private void OpenDetails()
    {
        if (ViewModel?.DetailsCommand is { } details && details.CanExecute(null)) details.Execute(null);
    }

    /// <summary>Right-click on a tile: the tool's menu at the pointer, as a game card's.</summary>
    private void OnStripRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is not { } vm || TileOf(e.OriginalSource as DependencyObject) is not { DataContext: ToolShowcaseTile picked } tile) return;
        e.Handled = true;
        if (SelectionMenu?.Invoke(picked.Card, tile, true) == true) return;
        tile.Focus();
        vm.Current = picked.Card;
        OpenMenu(picked.Card, tile, atPointer: true);
    }

    /// <summary>The ... beside Launch: the tool's menu, under the button.</summary>
    private void OnMoreClick(object sender, RoutedEventArgs e) => OpenCurrentMenu();

    /// <summary>The picked tool's menu under ... (its click, and the controller's Menu on Launch or ...).</summary>
    internal void OpenCurrentMenu()
    {
        if (ViewModel?.Current is { } tool) OpenMenu(tool, MoreButton, atPointer: false);
    }

    /// <summary>
    /// The tool's own menu (App.xaml's ToolItemContextMenu, the Tools page's): at the pointer for a right-click, else under
    /// <paramref name="anchor"/> with its first item focused, for the keyboard and the controller.
    /// </summary>
    private void OpenMenu(ToolCardViewModel tool, FrameworkElement anchor, bool atPointer)
    {
        var menu = (ContextMenu)FindResource("ToolItemContextMenu");
        if (_menuFor != null) _menuFor.IsContextMenuOpen = false;
        _menuFor = tool;
        tool.IsContextMenuOpen = true;
        menu.Closed -= OnMenuClosed;
        menu.Closed += OnMenuClosed;
        menu.DataContext = tool;
        if (atPointer)
        {
            menu.PlacementTarget = anchor;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
            return;
        }
        ButtonMenu.Open(menu, anchor);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (menu.IsOpen && menu.Items.Count > 0 && menu.Items[0] is MenuItem first) first.Focus();
        });
    }

    private void OnMenuClosed(object sender, RoutedEventArgs e)
    {
        ((ContextMenu)sender).Closed -= OnMenuClosed;
        if (_menuFor != null) _menuFor.IsContextMenuOpen = false;
        _menuFor = null;
    }

    /// <summary>X (the controller's Play) on a tile or on Launch: the picked tool starts, as X plays a game.</summary>
    internal void LaunchCurrent()
    {
        if (ViewModel?.OpenCommand is { } open && open.CanExecute(null)) open.Execute(null);
    }

    private static void Open(Border tile)
    {
        if (tile.DataContext is ToolShowcaseTile { Card: var tool } && tool.LaunchCommand.CanExecute(null)) tool.LaunchCommand.Execute(null);
    }

    /// <summary>The wheel scrolls the strip sideways, as the Library's tab strips do.</summary>
    private void OnStripWheel(object sender, MouseWheelEventArgs e)
    {
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - e.Delta);
        e.Handled = true;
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
    /// The tiles follow the view's height: larger in Fullscreen mode, smaller in a short window.
    /// A short view drops the chip and the facts first, then the name and buttons, so the strip keeps its room.
    /// </summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool fullScreen = ViewModel?.IsFullScreen == true;
        // The game strip's posters, to the pixel (LibraryView.OnShowcaseSizeChanged): the same height and width, so the
        // strip and the name above it stay where they are when the tab changes between games and apps.
        double tile = Math.Round(Math.Clamp(ActualHeight * 0.4, 120, fullScreen ? 246 : 198));
        if (Tiles.Resources["ToolTileHeight"] is not double was || Math.Abs(was - tile) >= 1)
        {
            double width = Math.Round(tile * 2 / 3);
            Tiles.Resources["ToolTileHeight"] = tile;
            Tiles.Resources["ToolTileWidth"] = width;
            Tiles.Resources["ToolTileIconSize"] = Math.Round(width * 0.6);
        }
        UpdateLayout();
        double hero = HeroRow.ActualHeight;
        var extras = hero < 190 ? Visibility.Collapsed : Visibility.Visible;
        Meta.Visibility = extras;
        Facts.Visibility = extras;
        Info.Visibility = hero < 110 ? Visibility.Hidden : Visibility.Visible;
    }
}
