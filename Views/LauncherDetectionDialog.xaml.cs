using System.Collections.Generic;
using System.Linq;
using System.Windows;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Shown the first time the user ever presses "Scan for Games" (see
/// ImportCoordinator.ScanForGamesAsync/DetectInstalledLaunchers), and only when at least one
/// launcher's own footprint turned up a game, so the user picks which ones TrayTrigger should
/// manage instead of every platform silently defaulting to "on" - or, at the other extreme,
/// having to discover and flip on each toggle manually from Settings. A launcher that isn't
/// installed, or is but has nothing installed under it, never appears here.
/// </summary>
public partial class LauncherDetectionDialog : Window
{
    private readonly List<DetectedLauncherOption> _options;

    public bool Confirmed { get; private set; }
    public IReadOnlyList<DetectedLauncher> EnabledLaunchers =>
        _options.Where(o => o.IsSelected).Select(o => o.Launcher).ToList();

    public LauncherDetectionDialog(List<DetectedLauncherOption> options)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);

        _options = options;
        OptionsItemsControl.ItemsSource = _options;

        Owner = WindowHelper.ActiveOwner();

        Loaded += (s, e) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
        };
    }

    private void SelectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var option in _options) option.IsSelected = true;
    }

    private void DeselectAllButton_Click(object sender, RoutedEventArgs e)
    {
        foreach (var option in _options) option.IsSelected = false;
    }

    private void EnableButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
        Close();
    }

    private void SkipButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
        Close();
    }
}
