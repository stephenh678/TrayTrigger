using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// The settings of one game, hosted on Game Details' Settings tab. The view model is replaced after a
/// Save or a Cancel (the new one starts clean from the game as it is), so what hangs off it is
/// rewired whenever the data context changes.
/// </summary>
public partial class GameEditPanel : UserControl
{
    private GameEditViewModel? _viewModel;

    public GameEditPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Attach(e.NewValue as GameEditViewModel);

        // Ctrl+Tab / Ctrl+Shift+Tab step through the tabs, as in a browser. A bubbling KeyDown, so a
        // recording hotkey box still gets the combination first.
        KeyDown += (_, e) =>
        {
            if (e.Handled || _viewModel == null) return;
            if (e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                _viewModel.MoveSection(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                e.Handled = true;
            }
        };

        // A field a link asked for is shown once the panel is on screen and laid out.
        Loaded += (_, _) => ShowRequestedField();
        IsVisibleChanged += (_, _) => ShowRequestedField();
    }

    private void OnFieldRequested() => ShowRequestedField();

    private FrameworkElement? TargetOf(GameEditViewModel.EditField field) => field switch
    {
        GameEditViewModel.EditField.LaunchHotkey => LaunchHotkeyRow,
        GameEditViewModel.EditField.RunOptionsCard => RunOptionsCard,
        GameEditViewModel.EditField.ProfileCard => ProfileCard,
        GameEditViewModel.EditField.DlssCard => DlssCard,
        GameEditViewModel.EditField.DisplayCard => DisplayCard,
        GameEditViewModel.EditField.ScriptsCard => ScriptsCard,
        _ => null,
    };

    /// <summary>
    /// The setting a link pointed at (About's hotkey list, Game Details' "Your setup"): scrolled to and outlined
    /// once it is on screen. A tab that has only just changed may not have shown the card yet, so it looks again
    /// after the next layout, a few times, before giving up on a card this PC doesn't show (DLSS without an NVIDIA card).
    /// </summary>
    private void ShowRequestedField(int attempt = 0)
    {
        if (_viewModel?.PendingField is not { } field || !IsVisible) return;
        var target = TargetOf(field);
        if (target is not { IsVisible: true })
        {
            if (attempt < 3) Dispatcher.BeginInvoke(() => ShowRequestedField(attempt + 1), DispatcherPriority.Loaded);
            else _viewModel.TakeFieldToShow();
            return;
        }
        _viewModel.TakeFieldToShow();
        FieldHighlight.Show(target);
    }

    // --- A picture dropped on an Artwork card ---

    private static string? DroppedFile(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop)) return null;
        try
        {
            return data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files[0] : null;
        }
        catch (Exception ex)
        {
            // An archive tool or a mail client can offer a file it then can't deliver (MainWindow.Window_Drop).
            LoggingService.Warn("GameEdit", $"Could not read the dropped picture: {ex.Message}");
            return null;
        }
    }

    private static ArtSlot SlotOf(object sender) =>
        sender is FrameworkElement { Tag: string tag } && Enum.TryParse(tag, out ArtSlot slot) ? slot : ArtSlot.Poster;

    private void OnArtDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && sender is Border card) card.SetResourceReference(Border.BorderBrushProperty, "BrushAccent");
    }

    private void OnArtDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnArtDragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border card) card.SetResourceReference(Border.BorderBrushProperty, "BrushBorder");
    }

    /// <summary>
    /// Deferred to a fresh dispatcher cycle for the same reason as MainWindow.Window_Drop: the crop window opened inside
    /// the OS drag loop can fail to repaint or close, and holds up the program the picture came from.
    /// </summary>
    private void OnArtDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        OnArtDragLeave(sender, e);
        if (DroppedFile(e.Data) is not { } file) return;
        var slot = SlotOf(sender);
        Window.GetWindow(this)?.Activate();
        Dispatcher.BeginInvoke(() => _viewModel?.TryUseImage(slot, file), DispatcherPriority.Background);
    }

    private void Attach(GameEditViewModel? viewModel)
    {
        if (_viewModel != null)
        {
            _viewModel.ValidationFailed -= OnValidationFailed;
            _viewModel.ScriptTestCompleted -= OnScriptTestCompleted;
            _viewModel.FieldRequested -= OnFieldRequested;
        }
        _viewModel = viewModel;
        if (viewModel == null) return;

        viewModel.CropImage = (path, banner) => CropArtDialog.Show(path, banner, Window.GetWindow(this));

        viewModel.ValidationFailed += OnValidationFailed;
        viewModel.ScriptTestCompleted += OnScriptTestCompleted;
        viewModel.FieldRequested += OnFieldRequested;
        Dispatcher.BeginInvoke(() => ShowRequestedField(), DispatcherPriority.Loaded);
        // The DLSS probe reads the driver and the game folder, so it runs here rather than in the view
        // model's constructor: the page opens at once and the card appears when there is something
        // true to put in it.
        _ = viewModel.Dlss.LoadAsync();
    }

    /// <summary>Save refused a value: the view model has already switched to a tab that shows it, so
    /// scroll the field into view and put the cursor in it. The reason is under the field.</summary>
    private void OnValidationFailed(GameEditViewModel.EditField field)
    {
        var box = field switch
        {
            GameEditViewModel.EditField.SteamAppId => SteamAppIdBox,
            GameEditViewModel.EditField.PreLaunchScript => PreLaunchScriptBox,
            GameEditViewModel.EditField.PostExitScript => PostExitScriptBox,
            GameEditViewModel.EditField.CpuCoresDelay => CpuCoresDelayBox,
            GameEditViewModel.EditField.Title => TitleBox,
            _ => PreLaunchTimeoutBox,
        };
        Dispatcher.BeginInvoke(() =>
        {
            box.BringIntoView();
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Change Category...: the Library's Change Category dialog. The choice waits for Save.</summary>
    private void ChangeCategory_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not GameEditViewModel vm) return;
        var dialog = CollectionsDialog.ForCategories($"\"{vm.Name}\"", vm.CategoryNames, vm.ExistingCategories, vm.ValidateNewCategory,
            TrayTrigger.Services.StoreGenres.For(vm.SourceGame));
        dialog.ConfirmWithDone();
        dialog.Owner = Window.GetWindow(this);
        if (dialog.ShowDialog() == true) vm.SetCategories(dialog.Ticked);
    }

    /// <summary>Change Collections...: the Library's Change Collections dialog for this game. The choice waits for Save.</summary>
    private void ChooseCollections_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not GameEditViewModel vm) return;
        var dialog = new CollectionsDialog("Change Collections", $"Pick a collection for \"{vm.Name}\", or type a new one, and press Add.",
            vm.BuildCollectionChoices(), vm.ValidateNewCollection,
            emptyText: "No collections yet. Type a name in the box above and press Add to start one.",
            noneChosenText: "Not in any collection.") { Owner = Window.GetWindow(this) };
        dialog.ConfirmWithDone();
        if (dialog.ShowDialog() == true) vm.Collections = dialog.Ticked;
    }

    private void OnScriptTestCompleted(ScriptTestReport report)
    {
        var dialog = new ScriptTestResultDialog(report) { Owner = Window.GetWindow(this) };
        dialog.ShowDialog();
    }
}
