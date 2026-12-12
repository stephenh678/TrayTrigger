using System.Windows;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Game Details as a side panel: over Fullscreen mode, and over the Library's Showcase view, it slides in from the right,
/// the full height of the Library, with the Library dimmed on the left (<see cref="SidePanelHost"/>, which Edit Tool
/// shares). LT/RT step to the game before or after; Left at the panel's left edge closes it, as B does. The other Library
/// views keep the dialog.
/// </summary>
public partial class GameDetailsDialog : ISidePanel
{
    // Narrower and the Overview's text column is too thin to read.
    private const double MinPanelWidth = 640;

    private SidePanelHost? _panel;

    /// <summary>Shown as the side panel, not the dialog.</summary>
    public bool IsSidePanel => _panel != null;

    /// <summary>Over Fullscreen mode, or the Showcase view on the Library page: the side panel.</summary>
    private static bool WantsSidePanel(Window? owner) =>
        owner is MainWindow main && main.LibraryPage.IsVisible
        && (main.IsFullScreen || main.DataContext is MainViewModel { SettingsVM.IsShowcaseView: true });

    /// <summary>Called from the constructor once the owner is known, after its own Closing handler (the prompt to save).</summary>
    private void SetUpSidePanel()
    {
        if (!WantsSidePanel(Owner)) return;
        _viewModel.ShownAsPanel = true;
        _panel = new SidePanelHost(this, (MainWindow)Owner, new SidePanelOptions(
            DefaultWidth: SidePanelHost.PanelWidth,
            MinWidth: MinPanelWidth,
            OpenInPlace: _viewModel.OpenInPlace,
            WaitUntilFilledIn: WaitUntilFilledInAsync,
            FocusFirst: FocusPlay,
            SavedWidth: () => _viewModel.PanelWidth,
            SaveWidth: width => _viewModel.PanelWidth = width,
            TakesArrows: () => _viewModel.IsViewerOpen || _viewModel.IsTrailerViewerOpen,
            ResizeName: "Resize Game Details"));
    }

    /// <summary>Until the game's details, its banner and the install facts are in (the host waits half a second at most).</summary>
    private async System.Threading.Tasks.Task WaitUntilFilledInAsync()
    {
        var deadline = System.DateTime.UtcNow.AddMilliseconds(500);
        while (System.DateTime.UtcNow < deadline
               && (_viewModel.IsLoading || !_viewModel.HasHeroImage || _backgroundLoads is { IsCompleted: false }))
            await System.Threading.Tasks.Task.Delay(25);
    }

    /// <summary>The panel's left edge as a drag handle (<see cref="SidePanelHost.NewResizeGrip"/>).</summary>
    internal static System.Windows.Controls.Primitives.Thumb NewResizeGrip() => SidePanelHost.NewResizeGrip("Resize Game Details");

    public bool CanStep(int direction) => _viewModel.CanStep?.Invoke(direction) == true;

    /// <summary>LT/RT: closes, at once, for the game before (-1) or after (1); the Library opens that one's panel in place.</summary>
    public void Step(int direction) =>
        _panel?.Step(CanStep(direction),
            request: () => _viewModel.StepRequested = direction,
            undo: () => _viewModel.StepRequested = 0);
}
