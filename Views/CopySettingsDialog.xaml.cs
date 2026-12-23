using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>
/// Copy Settings' box. It only picks: the caller copies and saves what <see cref="CopySettingsViewModel.Choice"/>
/// holds once it closes with true. A row reached with the arrows, Tab or the controller is picked as it is reached,
/// so the right pane always shows the game the focus is on.
/// </summary>
public partial class CopySettingsDialog : Window
{
    public CopySettingsDialog(CopySettingsViewModel viewModel)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);
        DataContext = viewModel;
        ViewModel = viewModel;
        GamesList.AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnRowFocused), handledEventsToo: true);
        Loaded += (_, _) => FocusPickedRow();
    }

    public CopySettingsViewModel ViewModel { get; }

    private void OnRowFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is ListBoxItem { DataContext: CopySettingsViewModel.Candidate row }) ViewModel.Selected = row;
    }

    /// <summary>Opens on the picked game's row, so Down moves on from it and Enter copies it.</summary>
    private void FocusPickedRow()
    {
        if (ViewModel.Selected == null)
        {
            FilterBox.Focus();
            return;
        }
        GamesList.ScrollIntoView(ViewModel.Selected);
        GamesList.UpdateLayout();
        if (GamesList.ItemContainerGenerator.ContainerFromItem(ViewModel.Selected) is ListBoxItem row) row.Focus();
    }

    /// <summary>A section's Deselect All shows only when the section has a line that can be ticked.</summary>
    public static IValueConverter AnyToUntick { get; } = new AnyToUntickConverter();

    private sealed class AnyToUntickConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is System.Collections.IEnumerable items && items.OfType<CopySettingsViewModel.LineChoice>().Any(l => l.CanTick)
                ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Binding.DoNothing;
    }

    private void UntickGroup_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not CollectionViewGroup group) return;
        foreach (var line in group.Items.OfType<CopySettingsViewModel.LineChoice>()) line.IsChecked = false;
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Choice == null) return;
        DialogResult = true;
    }
}
