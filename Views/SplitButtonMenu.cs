using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TrayTrigger.Views;

/// <summary>
/// A split button: the main half does the usual thing (Play, Add Game, Add Tool), the ▾ half beside it opens a menu of the
/// rest. Both halves sit together in one panel, styled SplitAccentHalf and SplitAccentDropHalf.
/// <list type="bullet">
/// <item><c>SplitButtonMenu.IsDrop="True"</c> on the ▾ half: a click opens its ContextMenu under the whole split button,
/// lined up with the main half, as a launcher's does.</item>
/// <item><c>SplitButtonMenu.OpensMenu="True"</c> on the main half: Alt+Down or F4 on it opens the same menu, as on any
/// split button.</item>
/// </list>
/// The ContextMenu takes its DataContext from <c>PlacementTarget.DataContext</c>, as any button menu here does.
/// </summary>
public static class SplitButtonMenu
{
    public static readonly DependencyProperty IsDropProperty = DependencyProperty.RegisterAttached(
        "IsDrop", typeof(bool), typeof(SplitButtonMenu), new PropertyMetadata(false, OnIsDropChanged));

    public static bool GetIsDrop(DependencyObject d) => (bool)d.GetValue(IsDropProperty);
    public static void SetIsDrop(DependencyObject d, bool value) => d.SetValue(IsDropProperty, value);

    public static readonly DependencyProperty OpensMenuProperty = DependencyProperty.RegisterAttached(
        "OpensMenu", typeof(bool), typeof(SplitButtonMenu), new PropertyMetadata(false, OnOpensMenuChanged));

    public static bool GetOpensMenu(DependencyObject d) => (bool)d.GetValue(OpensMenuProperty);
    public static void SetOpensMenu(DependencyObject d, bool value) => d.SetValue(OpensMenuProperty, value);

    private static void OnIsDropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase drop) return;
        drop.Click -= OnDropClick;
        if ((bool)e.NewValue) drop.Click += OnDropClick;
    }

    private static void OnOpensMenuChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement main) return;
        main.PreviewKeyDown -= OnMainKeyDown;
        if ((bool)e.NewValue) main.PreviewKeyDown += OnMainKeyDown;
    }

    private static void OnDropClick(object sender, RoutedEventArgs e) => Open((ButtonBase)sender);

    private static void OnMainKeyDown(object sender, KeyEventArgs e)
    {
        bool altDown = e.Key == Key.System && e.SystemKey == Key.Down;
        if (!altDown && e.Key != Key.F4) return;
        if (sender is not FrameworkElement { Parent: Panel split }) return;
        foreach (UIElement child in split.Children)
        {
            if (child is ButtonBase drop && GetIsDrop(drop))
            {
                Open(drop);
                e.Handled = true;
                return;
            }
        }
    }

    /// <summary>
    /// Opens the ▾ half's menu under the whole split button, as wide as the button (wider only if an item needs it),
    /// rather than at the 275 px every right-click menu starts from, and kept inside the window (<see cref="ButtonMenu"/>).
    /// </summary>
    public static void Open(ButtonBase drop)
    {
        if (drop.ContextMenu is not { } menu) return;
        var target = drop.Parent as FrameworkElement ?? drop;
        menu.MinWidth = target.ActualWidth;
        ButtonMenu.Open(menu, target);
    }
}
