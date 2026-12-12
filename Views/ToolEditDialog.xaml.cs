using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

public partial class ToolEditDialog : Window, ISidePanel
{
    private readonly ToolEditViewModel _viewModel;
    private readonly ToolEditPanel? _panelRequest;
    private SidePanelHost? _panel;

    // Saved or Cancel pressed: the close goes ahead without asking about edits.
    private bool _decided;

    // Asking whether to save as it closes: a save then closes nothing itself.
    private bool _asking;

    /// <summary>The tool was saved (Save Changes, or Save when asked on the way out).</summary>
    public bool Saved { get; private set; }

    /// <param name="showHotkey">Scrolls to the hotkey and outlines it (About's list of hotkeys opens the tool at it).</param>
    /// <param name="collections">The library's collections, for Which Games.</param>
    /// <param name="panel">Opened from a tool showcase: it slides in from the right as Game Details does, with Launch.</param>
    public ToolEditDialog(ToolEntry tool, IEnumerable<string> categories, IconExtractorService iconExtractorService, bool showHotkey = false,
        IEnumerable<string>? collections = null, ToolEditPanel? panel = null)
    {
        InitializeComponent();
        _panelRequest = panel;
        bool asPanel = panel is { AsSidePanel: true } && WindowHelper.ActiveOwner() is MainWindow { IsVisible: true };
        // Launch and ... in the header, in the dialog as in the side panel, as Game Details has Play and ... in both.
        if (panel != null)
        {
            LaunchButton.Visibility = Visibility.Visible;
            MoreButton.Visibility = Visibility.Visible;
            OpenFileLocationItem.Visibility = RemoveSeparator.Visibility = panel.OpenFileLocation != null ? Visibility.Visible : Visibility.Collapsed;
        }
        // The side panel's size follows the page; the dialog's, which the user sets, stays as it was.
        if (!asPanel) TrayTrigger.Services.WindowSizeMemory.Attach(this, "ToolEdit");
        WindowThemeService.PrepareForFirstShow(this);
        WindowHelper.RemoveMinimizeAndMaximize(this);
        var viewModel = new ToolEditViewModel(tool, categories, iconExtractorService);
        _viewModel = viewModel;
        viewModel.KnownCollections = (collections ?? Array.Empty<string>()).ToList();
        DataContext = viewModel;

        Owner = WindowHelper.ActiveOwner();

        // Esc cancels through the Cancel button (IsCancel), but not over unsaved edits. This
        // listens on the bubbling KeyDown, so an Esc a child already used - the hotkey recorder
        // while it is recording, a combo box closing its drop-down - never gets here.
        KeyDown += (s, e) =>
        {
            if (e.Key != Key.Escape || e.Handled || !viewModel.HasUnsavedChanges) return;
            e.Handled = true;
            switch (ModernDialog.PromptSaveChanges(this, viewModel.Name))
            {
                // A save that closes goes through RequestClose; one a field refuses leaves the dialog open, saying why.
                case DialogResultOption.Primary: viewModel.SaveCommand.Execute(null); break;
                case DialogResultOption.Secondary: viewModel.CancelCommand.Execute(null); break;
            }
        };

        Loaded += (s, e) =>
        {
            if (_panel == null) WindowThemeService.CenterOverOwner(this);
            Activate();
            if (showHotkey) FieldHighlight.Show(ToolHotkeyRow);
        };

        viewModel.RequestClose += success =>
        {
            Saved |= success;
            _decided = true;
            if (!_asking) Close();
        };

        // Closed any other way with edits not saved (a click beside the panel, Left, B, LT/RT): asked first, as Game Details asks.
        Closing += (s, e) =>
        {
            if (!e.Cancel && !ConfirmLeave()) e.Cancel = true;
        };

        if (asPanel && Owner is MainWindow main)
        {
            _panel = new SidePanelHost(this, main, new SidePanelOptions(
                DefaultWidth: SidePanelHost.PanelWidth,
                MinWidth: MinWidth,
                OpenInPlace: panel!.OpenInPlace,
                WaitUntilFilledIn: () => System.Threading.Tasks.Task.CompletedTask,
                FocusFirst: () => LaunchButton.Focus(),
                SavedWidth: () => panel.PanelWidth,
                SaveWidth: width => panel.PanelWidth = width,
                TakesArrows: () => false,
                ResizeName: "Resize Edit Tool"));
        }
    }

    /// <inheritdoc/>
    public bool IsSidePanel => _panel != null;

    /// <summary>For a check with nobody to answer: the next close lets the edits go without asking.</summary>
    internal void DiscardEdits() => _decided = true;

    public bool CanStep(int direction) => _panelRequest?.CanStep?.Invoke(direction) == true;

    /// <summary>LT/RT: closes for the tool before (-1) or after (1), asking about edits first; its panel opens in place.</summary>
    public void Step(int direction) =>
        _panel?.Step(CanStep(direction),
            request: () => _panelRequest!.StepRequested = direction,
            undo: () => _panelRequest!.StepRequested = 0);

    /// <summary>... : the tool's own menu of rarer actions, under the button, as Game Details' ... opens.</summary>
    private void OpenMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { ContextMenu: { } menu } button) ButtonMenu.Open(menu, button);
    }

    private void OpenFileLocation_Click(object sender, RoutedEventArgs e) => _panelRequest?.OpenFileLocation?.Invoke();

    /// <summary>Remove from Tools: asked over Edit Tool; once removed, Edit Tool closes and its edits go with the tool.</summary>
    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_panelRequest?.Remove?.Invoke() != true) return;
        _decided = true;
        Close();
    }

    /// <summary>Launch: once edits are saved or let go, the panel slides away and the tool starts.</summary>
    private void OnLaunchClick(object sender, RoutedEventArgs e)
    {
        if (_panelRequest == null || !ConfirmLeave()) return;
        _decided = true;
        _panelRequest.LaunchRequested = true;
        Close();
    }

    /// <summary>
    /// Whether it may close: with edits not saved, Save (a save a field refuses keeps it open, saying why), Don't Save or
    /// Cancel. While TrayTrigger is shutting down nobody can be asked.
    /// </summary>
    private bool ConfirmLeave()
    {
        if (_decided || !_viewModel.HasUnsavedChanges || Dispatcher.HasShutdownStarted) return true;
        _asking = true;
        try
        {
            switch (ModernDialog.PromptSaveChanges(this, _viewModel.Name))
            {
                case DialogResultOption.Primary:
                    _viewModel.SaveCommand.Execute(null);
                    return _decided;
                case DialogResultOption.Secondary:
                    _decided = true;
                    return true;
                default:
                    return false;
            }
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>Change Category...: the Tools page's Change Category dialog, a chip per category. The choice waits for Save.</summary>
    private void ChangeCategory_Click(object sender, RoutedEventArgs e)
    {
        var vm = (ToolEditViewModel)DataContext;
        var dialog = CollectionsDialog.ForCategories($"\"{vm.Name}\"", vm.CategoryNames, vm.ExistingCategories,
            ToolCatalog.ValidateNewCategoryName, forTools: true);
        dialog.ConfirmWithDone();
        dialog.Owner = this;
        if (dialog.ShowDialog() == true) vm.SetCategories(dialog.Ticked);
    }

    private void ChooseCollections_Click(object sender, RoutedEventArgs e)
    {
        var vm = (ToolEditViewModel)DataContext;
        // The library's collections, plus any this tool names that no game is in now (one deleted, or renamed by hand).
        var names = vm.KnownCollections.Concat(vm.OnlyForCollections)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var choices = names.Select(n => new CollectionChoice(n, vm.OnlyForCollections.Any(o => string.Equals(o, n, StringComparison.OrdinalIgnoreCase)))).ToList();
        var dialog = new CollectionsDialog("Choose Collections", "Limit this tool to games in the collections you add. Remove them all and it applies to every game.",
            choices, validateNew: null,
            emptyText: "No collections yet. Put games in collections from the Library's right-click menu, then come back.",
            noneChosenText: "No limit: this tool applies to every game.");
        dialog.ConfirmWithDone();
        dialog.Owner = this;
        if (dialog.ShowDialog() == true) vm.OnlyForCollections = dialog.Ticked;
    }
}
