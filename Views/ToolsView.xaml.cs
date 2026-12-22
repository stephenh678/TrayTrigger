using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

public partial class ToolsView : UserControl
{
    public ToolsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        ToolsShowcase.SelectClick = SelectFromShowcase;
        ToolsShowcase.SelectionMenu = OpenSelectionMenuFromShowcase;
        // The menu is App.xaml's (Fullscreen mode's Apps tab opens it too): a card it was opened on is let go when it closes.
        ((ContextMenu)FindResource("ToolItemContextMenu")).Closed += OnCardContextMenuClosed;
    }

    private ToolsViewModel? ViewModel => DataContext as ToolsViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ToolsViewModel oldViewModel) oldViewModel.SelectionClearRequested -= ClearSelection;
        if (e.NewValue is ToolsViewModel newViewModel) newViewModel.SelectionClearRequested += ClearSelection;
        if (e.OldValue is ToolsViewModel was) was.PropertyChanged -= OnViewModelPropertyChanged;
        if (e.NewValue is ToolsViewModel now) now.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>Drops every selected tool: a click away from the tools, a search or a tab change.</summary>
    public void ClearSelection()
    {
        _showcaseAnchor = null;
        if (ToolsList.SelectedItems.Count > 0) ToolsList.UnselectAll();
    }

    /// <summary>
    /// Every tool the current tab and search leave showing, for Ctrl+A. Driven from MainWindow's
    /// tunnelling window handler rather than this page's own KeyDown, as the library's is: a press
    /// on blank space leaves keyboard focus outside the page, and a bubbling handler here only ever
    /// sees keys that start inside it - which is why Ctrl+A used to need a tool clicked first.
    /// </summary>
    public void SelectAllTools()
    {
        ToolsList.SelectAll();
    }

    /// <summary>The tool Ctrl+clicked last on the Showcase strip: Shift+click selects from it.</summary>
    private ToolCardViewModel? _showcaseAnchor;

    /// <summary>
    /// A click on the Showcase strip. Ctrl+click adds a tool to the selection or takes it out, Shift+click selects from the
    /// last one clicked, and a plain click drops the selection, as on the Library's strip. The list behind the Showcase holds
    /// the selection, so the bar, the menu and the keys work as in the other views.
    /// </summary>
    internal bool SelectFromShowcase(ToolCardViewModel tool, ModifierKeys modifiers)
    {
        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            int from = ToolsList.Items.IndexOf(_showcaseAnchor ?? ViewModel?.Showcase.Current), to = ToolsList.Items.IndexOf(tool);
            if (from < 0) from = to;
            for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++)
                if (i >= 0 && !ToolsList.SelectedItems.Contains(ToolsList.Items[i])) ToolsList.SelectedItems.Add(ToolsList.Items[i]);
            return true;
        }
        if (!modifiers.HasFlag(ModifierKeys.Control))
        {
            ClearSelection();
            return false;
        }
        if (ToolsList.SelectedItems.Contains(tool)) ToolsList.SelectedItems.Remove(tool);
        else ToolsList.SelectedItems.Add(tool);
        _showcaseAnchor = tool;
        return true;
    }

    /// <summary>A right-click or the menu key on the strip: the selection's menu for a tool in it, else the selection goes and the tool's own opens.</summary>
    private bool OpenSelectionMenuFromShowcase(ToolCardViewModel tool, FrameworkElement tile, bool atPointer)
    {
        if (ViewModel is not { } viewModel) return false;
        if (!viewModel.HasMultipleSelection || !viewModel.SelectedTools.Contains(tool))
        {
            ClearSelection();
            return false;
        }
        var menu = (ContextMenu)FindResource("ToolBatchContextMenu");
        menu.DataContext = viewModel;
        if (!atPointer)
        {
            ButtonMenu.Open(menu, tile);
            // Its first item focused, as the tool's own menu is for the keyboard and the controller.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
            {
                if (menu.IsOpen && menu.Items.OfType<MenuItem>().FirstOrDefault() is { } first) first.Focus();
            });
            return true;
        }
        menu.PlacementTarget = tile;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
        return true;
    }

    /// <summary>True while the filter flyout is open, so the window can leave Escape to it.</summary>
    public bool IsFilterFlyoutOpen => FilterFlyoutControl.IsOpen;

    /// <summary>
    /// The undo toast is held while the pointer is over it or keyboard focus is inside it, and its 10-second window
    /// pauses. Also re-read when the toast shows or hides, as the Library's: a hidden toast can keep keyboard focus.
    /// </summary>
    private void OnUndoToastHoldChanged(object sender, System.Windows.Input.MouseEventArgs e) => UpdateUndoToastHold(sender);

    private void OnUndoToastFocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateUndoToastHold(sender);

    private void UpdateUndoToastHold(object sender)
    {
        if (sender is not FrameworkElement toast) return;
        ViewModel?.SetUndoToastHeld(toast.IsVisible && (toast.IsMouseOver || toast.IsKeyboardFocusWithin));
    }

    /// <summary>
    /// Selects one tool in the list, brings it into view and outlines it until the next click or key press (a result
    /// of the window's search), as a setting result is. One selected tool has no outline of its own, so without this
    /// the page opened with nothing to say which tool was found.
    /// </summary>
    public void ShowTool(ToolCardViewModel tool)
    {
        if (ViewModel?.IsShowcaseView == true)
        {
            ToolsShowcase.ShowTool(tool);
            return;
        }
        ToolsList.SelectedItem = tool;
        Dispatcher.InvokeAsync(() =>
        {
            ToolsList.ScrollIntoView(tool);
            ToolsList.UpdateLayout();
            if (ToolsList.ItemContainerGenerator.ContainerFromItem(tool) is FrameworkElement card) FieldHighlight.Show(card);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Puts the caret in the tools search box and selects what is there (Ctrl+F).</summary>
    public void FocusSearchBox() => ToolsSearchBox.FocusBox();

    /// <summary>
    /// Puts focus on the tools on screen, as a tab is changed from the keyboard: the Showcase's picked one, or the first, selected
    /// too (as the Library's Details List does), since Enter, F2 and Delete act on the selected tool.
    /// </summary>
    public void FocusTools()
    {
        if (ToolsShowcase.IsVisible)
        {
            ToolsShowcase.FocusCurrent();
            return;
        }
        if (ToolsList.Items.Count == 0) return;
        ToolsList.SelectedIndex = 0;
        ToolsList.ScrollIntoView(ToolsList.Items[0]);
        ToolsList.UpdateLayout();
        (ToolsList.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(ShellAppResolver.IdListFormat)
            ? DropEffectFor(e.AllowedEffects)
            : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>
    /// Copy when the source allows it, else Link. An app dragged from shell:AppsFolder only allows Link
    /// (there is no file to copy, so the desktop makes a shortcut of it), and asking for Copy there makes
    /// Windows refuse the drop before it arrives. Adding a tool changes nothing at the source either way.
    /// </summary>
    internal static DragDropEffects DropEffectFor(DragDropEffects allowed) =>
        allowed.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : allowed.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
        : DragDropEffects.None;

    /// <summary>
    /// Handled here so the drop never bubbles to the window's game import. Deferred to a fresh
    /// dispatcher cycle for the same reason as MainWindow.Window_Drop: a dialog opened inside the
    /// OS drag loop can fail to repaint or close. Files are used when the drop has them; apps dragged
    /// from shell:AppsFolder come with no file path, only shell items, which are read before the
    /// deferral because the drag's data isn't readable once it ends.
    /// </summary>
    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (ViewModel is not { } viewModel) return;

        // A source can offer file names that aren't on disk alongside its shell items; those go to the shell items.
        string[]? files = ReadDroppedFiles(e.Data);
        if (files != null && files.Any(f => File.Exists(f) || Directory.Exists(f)))
        {
            Dispatcher.BeginInvoke(new Action(() => viewModel.HandleDrop(files)), DispatcherPriority.Background);
            return;
        }

        var apps = ReadDroppedShellItems(e.Data);
        if (apps.Count > 0)
        {
            Dispatcher.BeginInvoke(new Action(() => viewModel.HandleShellDrop(apps)), DispatcherPriority.Background);
        }
    }

    private static string[]? ReadDroppedFiles(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop)) return null;
        try
        {
            return data.GetData(DataFormats.FileDrop) as string[];
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Tools", $"Could not read the dropped files: {ex.Message}");
            return null;
        }
    }

    private static List<ShellApp> ReadDroppedShellItems(IDataObject data)
    {
        if (!data.GetDataPresent(ShellAppResolver.IdListFormat)) return [];
        try
        {
            return data.GetData(ShellAppResolver.IdListFormat) is MemoryStream stream
                ? ShellAppResolver.FromIdListArray(stream.ToArray())
                : [];
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Tools", $"Could not read the dropped apps: {ex.Message}");
            return [];
        }
    }

    /// <summary>The list's selection (Ctrl+click, Shift+click, Ctrl+A) is what the batch menu edits.</summary>
    private void OnToolsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel?.SetSelection(ToolsList.SelectedItems.OfType<ToolCardViewModel>());
    }

    /// <summary>
    /// Right-clicking a tool that is part of a multi-selection opens the batch menu for the whole
    /// selection, as in the Library; anything else opens the tool's own menu.
    /// </summary>
    private void OnCardContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not ToolCardViewModel card || ViewModel is not { } viewModel) return;

        bool batch = viewModel.HasMultipleSelection && viewModel.SelectedTools.Contains(card);

        // A card left marked by a menu that closed without raising Closed is cleared first. The batch menu
        // marks no card: the selection already shows what it applies to, and lifting the one under the
        // cursor would read as if the menu were about it alone (the Library does the same).
        if (_contextMenuCard != null) _contextMenuCard.IsContextMenuOpen = false;
        _contextMenuCard = batch ? null : card;
        if (!batch) card.IsContextMenuOpen = true;

        var menu = (ContextMenu)FindResource(batch ? "ToolBatchContextMenu" : "ToolItemContextMenu");
        menu.DataContext = batch ? viewModel : card;
        menu.PlacementTarget = element;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>A plain click selects one tool in the other views but not in the Showcase: changing to or from it drops the selection.</summary>
    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToolsViewModel.IsShowcaseView)) ClearSelection();
    }

    /// <summary>The card whose own right-click menu is open, if any (see <see cref="ToolCardViewModel.IsContextMenuOpen"/>).</summary>
    private ToolCardViewModel? _contextMenuCard;

    private void OnCardContextMenuClosed(object sender, RoutedEventArgs e)
    {
        if (_contextMenuCard == null) return;
        _contextMenuCard.IsContextMenuOpen = false;
        _contextMenuCard = null;
    }

    /// <summary>The selection bar's More: the batch right-click menu, opened above the bar.</summary>
    private void OnSelectionBarMore(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;
        var menu = (ContextMenu)Resources["ToolBatchContextMenu"];
        menu.DataContext = viewModel;
        ButtonMenu.Open(menu, (FrameworkElement)sender, above: true);
    }

    private void OnSelectionBarClear(object sender, RoutedEventArgs e) => ClearSelection();

    /// <summary>
    /// The two keys that need the list itself focused, bubbling so a focused control that uses the
    /// key (a button taking Enter, an open dropdown taking Esc) gets it first: Enter or Ctrl+Enter
    /// launches, F2 renames, each when exactly one tool is selected. The library's Enter works the
    /// same way, through its ListBox InputBindings.
    ///
    /// <para>Ctrl+F, Ctrl+A, Delete and Escape are not here. They are the library's page-wide keys
    /// and are handled beside it in MainWindow.Window_PreviewKeyDown, which sees the key wherever
    /// focus is - a bubbling handler on this page misses every press made after a click on blank
    /// space, which is how Ctrl+A came to need a tool clicked first.</para>
    /// </summary>
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;
        if (Keyboard.FocusedElement is TextBox) return;

        var selected = viewModel.SelectedTools;
        if (selected.Count != 1 || !ToolsList.IsKeyboardFocusWithin) return;

        if (e.Key == Key.Enter && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control)
        {
            viewModel.Launch(selected[0]);
            e.Handled = true;
        }
        else if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None)
        {
            viewModel.Rename(selected[0]);
            e.Handled = true;
        }
    }
}
