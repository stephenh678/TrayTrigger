using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TrayTrigger.Views;

/// <summary>
/// The tray menu: a ContextMenu with a footer that stays put below the rows. The rows scroll when the menu is taller
/// than the screen; the footer (Exit TrayTrigger) does not, so it is always one click away. The template is
/// TrayContextMenuStyle in App.xaml.
/// </summary>
public class TrayContextMenu : ContextMenu
{
    public static readonly DependencyProperty FooterProperty =
        DependencyProperty.Register(nameof(Footer), typeof(object), typeof(TrayContextMenu), new PropertyMetadata(null));

    /// <summary>Shown under the scrolling rows, outside the scroll area.</summary>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }
}

/// <summary>
/// A row in <see cref="TrayContextMenu.Footer"/>. It is not one of the menu's items, so the menu does not highlight it,
/// press it on Enter or move to it with the arrow keys; this row does those itself, the same as the rows above it.
/// </summary>
public class TrayFooterMenuItem : MenuItem
{
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        IsHighlighted = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        IsHighlighted = IsKeyboardFocused;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        IsHighlighted = true;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        IsHighlighted = IsMouseOver;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        OnClick();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
            case Key.Space:
                e.Handled = true;
                OnClick();
                return;
            case Key.Up:
            case Key.Down:
                // Up goes back to the last row above; Down wraps to the top, as the menu's own rows do.
                e.Handled = true;
                MoveFocus(new TraversalRequest(e.Key == Key.Up ? FocusNavigationDirection.Up : FocusNavigationDirection.Down));
                return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnClick()
    {
        // Close the menu first: the row's command may show a window or end the app.
        for (DependencyObject? parent = this; parent != null; parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
        {
            if (parent is ContextMenu menu)
            {
                menu.IsOpen = false;
                break;
            }
        }
        base.OnClick();
    }
}
