using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

public partial class GameDetailsDialog : Window
{
    private readonly GameDetailsViewModel _viewModel;
    private readonly double _defaultWidth;
    private readonly double _defaultHeight;

    public GameDetailsDialog(GameDetailsViewModel viewModel)
    {
        InitializeComponent();
        _defaultWidth = Width;
        _defaultHeight = Height;
        // Taller than a small screen's work area: fit it, rather than push the buttons off the bottom.
        var work = SystemParameters.WorkArea;
        if (Height > work.Height) Height = Math.Max(MinHeight, work.Height - 24);
        if (Width > work.Width) Width = Math.Max(MinWidth, work.Width - 24);
        _viewModel = viewModel;
        WindowThemeService.PrepareForFirstShow(this);
        WindowHelper.RemoveMinimizeAndMaximize(this);
        DataContext = viewModel;
        viewModel.DialogOwner = this;

        viewModel.RequestClose += () =>
        {
            Dispatcher.Invoke(Close);
        };

        if (WindowHelper.ActiveOwner() is { } main && main != this)
        {
            Owner = main;
        }
        // Over the full-screen Library: a card with no title bar, over the Library dimmed behind it, so it reads as part
        // of the TV view and not a desktop window. Close, Esc and the controller's B still close it.
        if (Owner is MainWindow { IsFullScreen: true } fullScreen && !WantsSidePanel(Owner))
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            BorderThickness = new Thickness(1);
            SetResourceReference(BorderBrushProperty, "BrushBorderStrong");
            fullScreen.DimWhileOpen(this);
        }

        // Play, Remove and Close Game ask before they close the page over edits; so does closing it.
        viewModel.ConfirmLeave = ConfirmLeave;
        // Copy Settings asks the same question but leaves the page open, and starts the Settings tab again: from then
        // on there are no edits, so a Don't Save given for the copy doesn't stand for new edits when the page closes.
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GameDetailsViewModel.EditViewModel) && _viewModel.EditViewModel == null) _discardConfirmed = false;
        };
        Closing += (s, e) =>
        {
            // A note being typed is kept, as leaving its box keeps it: it never asks.
            _viewModel.SaveNotes();
            if (!ConfirmLeave()) e.Cancel = true;
        };
        // After the prompt above: the panel slides out only once it is really closing.
        SetUpSidePanel();

        Loaded += (s, e) =>
        {
            if (!IsSidePanel) WindowThemeService.CenterOverOwner(this);
            Activate();
            LoadDetailsInBackground();
        };
        Closed += (s, e) => _viewModel.StopBackgroundWork();
        // A run finished, or a check was turned off, while the page is open: the Your PC card and the pill follow.
        Action pcChecksChanged = () => Dispatcher.BeginInvoke(new Action(_viewModel.RefreshPcChecks));
        PcChecksState.Changed += pcChecksChanged;
        Closed += (s, e) => PcChecksState.Changed -= pcChecksChanged;
        // The pill: the Your PC card on screen, outlined, as a link to a setting lands on it.
        viewModel.YourPcCardRequested += () => FieldHighlight.Show(YourPcCard);
        // Fullscreen's hints follow the keyboard that is showing: one left open in a closed window would keep them on typing.
        Closed += (s, e) => NotesKeyboard.Close();

        // The screenshot viewer takes the arrows and Esc while it is open; focus goes into it, and back to the tile after.
        PreviewKeyDown += OnViewerPreviewKeyDown;
        // A real key: a keyboard is at hand, so the on-screen one goes, as the Library's does.
        PreviewKeyDown += (_, e) => { if (!GamepadNavigator.IsSendingKey && NotesKeyboard.IsOpen) NotesKeyboard.Close(); };
        // Focus leaves the box the keyboard types in (the note's, the journal's, an entry's): the keyboard goes.
        NotesScroll.AddHandler(UIElement.LostKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler((_, e) =>
        {
            if (e.OriginalSource is TextBox) NotesKeyboard.Close();
        }), handledEventsToo: true);
        InitTrailerViewer();
        viewModel.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(GameDetailsViewModel.IsEditingNotes))
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(MoveFocusForNotes));
            if (e.PropertyName == nameof(GameDetailsViewModel.IsAddingJournalEntry))
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(MoveFocusForJournal));
            if (e.PropertyName == nameof(GameDetailsViewModel.IsViewerOpen))
            {
                // Closed full screen (Close isn't there, but a picture that fails to load can close it): the window goes back.
                if (!_viewModel.IsViewerOpen && IsMediaFullScreen(ScreenshotViewer)) LeaveMediaFullScreen();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(MoveFocusForViewer));
            }
        };
    }

    /// <summary>Focus leaves the note's box: what was typed in it is saved, as a setting is. The journal's box is left as it is.</summary>
    private void NotesBox_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => _viewModel.SaveNoteBox();

    /// <summary>Edit puts the cursor at the end of the note; Done goes back to Edit (or Add a Note, if it was emptied).</summary>
    private void MoveFocusForNotes()
    {
        if (_viewModel.IsEditingNotes)
        {
            NotesBox.Focus();
            NotesBox.CaretIndex = NotesBox.Text.Length;
            OpenNotesKeyboard();
        }
        else
        {
            CloseNotesKeyboard();
            if (!_viewModel.IsNotesTab) return;
            if (_viewModel.HasNotes) EditNoteButton.Focus();
            else AddNoteButton.Focus();
        }
    }

    /// <summary>
    /// A box on the Notes tab (the note's, the journal's, an entry's) has focus in Fullscreen mode with a controller:
    /// TrayTrigger's own keyboard to type in it, as the Library's search has. A real keyboard, or a click, needs none.
    /// </summary>
    internal void OpenNotesKeyboard()
    {
        if (Owner is not MainWindow { IsFullScreen: true } || CouchBarViewModel.Instance.Input != CouchInput.Controller) return;
        if (System.Windows.Input.Keyboard.FocusedElement is not TextBox box || !IsNotesTextBox(box)) return;
        NotesKeyboard.Open(box);
    }

    /// <summary>A box to type in on the Notes tab: A on it opens the keyboard again (GamepadNavigator).</summary>
    internal bool IsNotesTextBox(TextBox box) => IsNotesTab && NotesScroll.IsAncestorOf(box);

    private bool IsNotesTab => _viewModel.IsNotesTab;

    /// <summary>
    /// Add is as tall as the box while it holds one line, as a button beside a text box is in Settings (the key boxes'
    /// Check), and stays that height at the top as the box grows with more lines.
    /// </summary>
    private void JournalBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (JournalBox.LineCount <= 1 && JournalBox.ActualHeight > 0) AddJournalButton.Height = JournalBox.ActualHeight;
    }

    /// <summary>Enter adds the entry; Shift+Enter starts a new line in it; Esc closes the box, keeping what was typed.</summary>
    private void JournalBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            e.Handled = true;
            _viewModel.CloseAddingEntry();
            return;
        }
        if (e.Key != System.Windows.Input.Key.Enter || System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) return;
        e.Handled = true;
        _viewModel.AddJournalEntry();
    }

    /// <summary>Focus left the journal's box: it closes if nothing is typed in it.</summary>
    private void JournalBox_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        // Not while focus only moves to Add beside it, which then adds what was typed.
        if (ReferenceEquals(e.NewFocus, AddJournalButton)) return;
        _viewModel.CloseAddingEntryIfEmpty();
    }

    /// <summary>Add Entry opens the box with the cursor in it (and the keyboard, in Fullscreen mode); once it closes, focus is back on Add Entry.</summary>
    private void MoveFocusForJournal()
    {
        if (_viewModel.IsAddingJournalEntry)
        {
            JournalBox.Focus();
            JournalBox.CaretIndex = JournalBox.Text.Length;
            OpenNotesKeyboard();
        }
        else if (_viewModel.IsNotesTab)
        {
            // Only when focus went nowhere with the box (Enter, Esc, Add): never away from what was clicked instead.
            var focused = System.Windows.Input.Keyboard.FocusedElement;
            if (focused is null || ReferenceEquals(focused, this) || ReferenceEquals(focused, JournalBox) || ReferenceEquals(focused, AddJournalButton))
                AddEntryButton.Focus();
        }
    }

    /// <summary>Edit on an entry: its box takes focus, the cursor at the end, and the keyboard opens in Fullscreen mode.</summary>
    private void JournalEntryBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true || sender is not TextBox box) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            box.Focus();
            box.CaretIndex = box.Text.Length;
            OpenNotesKeyboard();
        }));
    }

    /// <summary>Focus leaves an entry's box: what was typed is saved, as the note's box saves.</summary>
    private void JournalEntryBox_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: JournalEntryViewModel row }) _viewModel.SaveEntry(row);
    }

    /// <summary>
    /// Delete on an entry (before its command removes the row): once the row has gone, focus goes to the entry that takes
    /// its place (the next one down, else the one above), on its Pin and never its Delete, so a second press can't remove
    /// another; with none left, to Add Entry. Otherwise focus went with the row and Tab or the D-pad began again at the top.
    /// </summary>
    private void JournalDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { IsKeyboardFocused: true, DataContext: JournalEntryViewModel row }) return;
        int index = _viewModel.JournalEntries.IndexOf(row);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            int count = _viewModel.JournalEntries.Count;
            if (count == 0)
            {
                AddEntryButton.Focus();
                return;
            }
            if (JournalList.ItemContainerGenerator.ContainerFromIndex(Math.Clamp(index, 0, count - 1)) is ContentPresenter presenter
                && presenter.ContentTemplate?.FindName("PinButton", presenter) is Button pin)
                pin.Focus();
        }));
    }

    private void JournalUndo_HoldChanged(object sender, System.Windows.Input.MouseEventArgs e) => UpdateJournalUndoHold();

    private void JournalUndo_FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateJournalUndoHold();

    private void CopyUndo_HoldChanged(object sender, System.Windows.Input.MouseEventArgs e) => UpdateCopyUndoHold();

    private void CopyUndo_FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateCopyUndoHold();

    private void UpdateCopyUndoHold() =>
        _viewModel.SetCopyUndoHeld(CopyUndoToast.IsVisible && (CopyUndoToast.IsMouseOver || CopyUndoToast.IsKeyboardFocusWithin));

    private void UpdateJournalUndoHold() =>
        _viewModel.SetJournalUndoHeld(JournalUndoToast.IsVisible && (JournalUndoToast.IsMouseOver || JournalUndoToast.IsKeyboardFocusWithin));

    internal void CloseNotesKeyboard() => NotesKeyboard.Close();

    /// <summary>The keyboard for the note is open: the controller types on it (GamepadNavigator).</summary>
    internal bool IsNotesKeyboardOpen => NotesKeyboard.IsOpen;

    internal CouchKeyboard NotesKeys => NotesKeyboard;

    /// <summary>The install drive, size and PC summary, loading; the side panel waits a moment for them before it slides in.</summary>
    private System.Threading.Tasks.Task? _backgroundLoads;

    private void LoadDetailsInBackground() =>
        _backgroundLoads = System.Threading.Tasks.Task.WhenAll(
            _viewModel.LoadInstallDriveAsync(), _viewModel.LoadInstallSizeAsync(), _viewModel.LoadPcSummaryAsync());

    /// <summary>Left and Right step through the screenshots, Esc closes the viewer, not the page.</summary>
    private void OnViewerPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_viewModel.IsTrailerViewerOpen)
        {
            if (HandleTrailerViewerKey(e.Key)) e.Handled = true;
            return;
        }
        if (!_viewModel.IsViewerOpen) return;
        // Full screen, Esc (or B) leaves full screen first; F, or the controller's View, goes in and out.
        if (e.Key == System.Windows.Input.Key.F || (e.Key == System.Windows.Input.Key.Escape && IsMediaFullScreen(ScreenshotViewer)))
        {
            ToggleScreenshotFullScreen();
            e.Handled = true;
            return;
        }
        var command = e.Key switch
        {
            System.Windows.Input.Key.Escape => _viewModel.CloseViewerCommand,
            System.Windows.Input.Key.Left => _viewModel.ViewerPreviousCommand,
            System.Windows.Input.Key.Right => _viewModel.ViewerNextCommand,
            _ => null
        };
        if (command == null) return;
        command.Execute(null);
        e.Handled = true;
    }

    /// <summary>
    /// The button went down on the dark around the picture. Only then does letting go there close the viewer: a double-click
    /// that takes the picture out of full screen can let go over the dark, once the window is back to its size.
    /// </summary>
    private bool _pressedOnViewerDark;

    private void ScreenshotViewer_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        _pressedOnViewerDark = ReferenceEquals(e.OriginalSource, ScreenshotViewer);

    /// <summary>A click on the dark around the picture closes the viewer (not in full screen); a click on the picture or a button doesn't.</summary>
    private void ScreenshotViewer_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        bool pressedOnDark = _pressedOnViewerDark;
        _pressedOnViewerDark = false;
        if (pressedOnDark && ReferenceEquals(e.OriginalSource, ScreenshotViewer) && !IsMediaFullScreen(ScreenshotViewer)) _viewModel.CloseViewerCommand.Execute(null);
    }

    /// <summary>A double-click on the picture fills the screen with it, or puts it back, as a trailer's does.</summary>
    private void ScreenshotImage_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        ToggleScreenshotFullScreen();
        e.Handled = true;
    }

    private void OnScreenshotFullScreenClick(object sender, RoutedEventArgs e) => ToggleScreenshotFullScreen();

    private void ToggleScreenshotFullScreen()
    {
        if (IsMediaFullScreen(ScreenshotViewer)) LeaveMediaFullScreen();
        else EnterMediaFullScreen(ScreenshotViewerParts);
    }

    /// <summary>Into the viewer on Next when it opens, so the keyboard and the controller are in it; back to the screenshot's tile when it closes.</summary>
    private void MoveFocusForViewer()
    {
        if (_viewModel.IsViewerOpen)
        {
            ViewerNextButton.Focus();
            return;
        }
        if (_viewModel.ViewerTile is { } tile && FindTileButton(MediaScroll, tile) is { } button) button.Focus();
    }

    private static Button? FindTileButton(DependencyObject root, object tile)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is Button { DataContext: var data } button && ReferenceEquals(data, tile)) return button;
            if (FindTileButton(child, tile) is { } found) return found;
        }
        return null;
    }

    private bool _discardConfirmed;

    /// <summary>
    /// True when nothing in Settings is open to lose, or once the player has saved it or said not to. Asked once:
    /// after Don't Save, the rest of the closing goes through without asking again. A Save that a field refuses
    /// keeps the page open on Settings, with the reason under the field, as the Save button does.
    /// </summary>
    private bool ConfirmLeave()
    {
        // While TrayTrigger is shutting down nobody can be asked, and the close goes ahead whatever the answer.
        if (_discardConfirmed || !_viewModel.HasUnsavedEdits || Dispatcher.HasShutdownStarted) return true;
        switch (ModernDialog.PromptSaveChanges(this, _viewModel.Game.Name))
        {
            case DialogResultOption.Primary:
                _viewModel.EditViewModel?.SaveCommand.Execute(null);
                // A save replaces the editor with a clean one; a refused save leaves the edits where they were.
                if (!_viewModel.HasUnsavedEdits) return true;
                _viewModel.ShowSettings();
                return false;
            case DialogResultOption.Secondary:
                _discardConfirmed = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>The game's banner has been found and is on show. Diagnostics wait for it before they capture.</summary>
    internal bool HasHeroImage => _viewModel.HasHeroImage;

    /// <summary>The Settings tab's editor, once the tab has been opened. Diagnostics drive it directly.</summary>
    internal GameEditViewModel? EditViewModel => _viewModel.EditViewModel;

    /// <summary>Opens the Settings tab, on one of its own tabs when given: what Edit and the card menu's Edit do.</summary>
    public void ShowSettings(GameEditSection? section = null) => _viewModel.ShowSettings(section);

    /// <summary>Opens the menu a button carries (the ... menu, the info-source menu) beneath it, inside the dialog.</summary>
    private void OpenMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button) ButtonMenu.Open(menu, button);
    }

    /// <summary>
    /// Use the size the player last left this window at, in place of the XAML default. Ignored
    /// when it is missing, below the window's minimum, or larger than the work area, so a size
    /// saved on a bigger display can't come back too big to reach its buttons.
    /// </summary>
    public void ApplySavedSize(double? width, double? height)
    {
        if (width is not double w || height is not double h || double.IsNaN(w) || double.IsNaN(h)) return;
        var workArea = SystemParameters.WorkArea;
        if (w < MinWidth || h < MinHeight || w > workArea.Width || h > workArea.Height) return;
        Width = w;
        Height = h;
    }

    /// <summary>
    /// The size to remember, read once the window has closed; null when it is at the XAML default,
    /// so a player who never resized it keeps following the default if that is ever changed.
    /// </summary>
    public (double Width, double Height)? SizeToRemember
    {
        get
        {
            // Closed with a screenshot or trailer full screen: the size from before it, not the screen's.
            double width = Math.Round(_sizeBeforeClosedFullScreen?.Width ?? ActualWidth), height = Math.Round(_sizeBeforeClosedFullScreen?.Height ?? ActualHeight);
            if (width <= 0 || height <= 0) return null;
            return width == _defaultWidth && height == _defaultHeight ? null : (width, height);
        }
    }

    /// <summary>
    /// Drop straight into the match picker once the dialog's first load settles. Used by the
    /// library card's "Change Match..." item, which opens this dialog only to reach the picker -
    /// having to click Change Match again on arrival would defeat the point.
    ///
    /// It has to wait: ChangeMatchCommand is gated on CanChangeMatch, which is false while the
    /// details are still on their way in, so firing it at Loaded would silently do nothing.
    /// </summary>
    public void OpenMatchPickerWhenReady()
    {
        if (_viewModel.CanChangeMatch)
        {
            QueueMatchPicker();
            return;
        }

        void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(GameDetailsViewModel.CanChangeMatch) || !_viewModel.CanChangeMatch)
                return;

            _viewModel.PropertyChanged -= OnPropertyChanged;
            QueueMatchPicker();
        }

        _viewModel.PropertyChanged += OnPropertyChanged;

        // The picker is modal, so it must not open from inside the load-completion callback that
        // raised CanChangeMatch - that would block the rest of that method behind the dialog.
        Closed += (s, e) => _viewModel.PropertyChanged -= OnPropertyChanged;
    }

    private void QueueMatchPicker() => Dispatcher.BeginInvoke(
        DispatcherPriority.Background,
        () =>
        {
            if (IsLoaded && _viewModel.ChangeMatchCommand.CanExecute(null))
                _viewModel.ChangeMatchCommand.Execute(null);
        });

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>Puts focus on Play, for the controller: A opens Game Details, A again plays.</summary>
    internal void FocusPlay()
    {
        if (PlayButton.IsVisible && PlayButton.IsEnabled) PlayButton.Focus();
    }
}
