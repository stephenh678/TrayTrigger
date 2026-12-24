using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// The optional filter row at the top of the tray menu (Settings › Tray Menu › "Show a
/// filter box at the top of the tray menu"). It is one more row of the existing menu, not a window:
/// typing filters in place by hiding the menu's own rows and inserting result rows built exactly
/// like the menu's game rows, so icons, compact layout and launching are unchanged. The menu keeps the
/// size it opened with while a query is showing, so nothing moves under the typing. Clearing the box
/// (or closing the menu) puts the menu back as it was.
/// </summary>
public partial class App
{
    /// <summary>A rebuild that arrived while the tray menu was open (a session starting, the library
    /// changing). Replacing the menu would close it and lose the query, so it waits for Closed.</summary>
    private bool _trayMenuRebuildPending;

    /// <summary>
    /// The container for the search box. A ContextMenu wraps anything that isn't a MenuItem or
    /// Separator in a MenuItem of its own, and a plain MenuItem treats Enter and Space as a click and
    /// closes the menu on a mouse click. This one never activates: keys go to the box inside it.
    /// </summary>
    private sealed class TraySearchRow : MenuItem
    {
        public TraySearchRow()
        {
            StaysOpenOnClick = true;
            Focusable = false;
        }

        protected override void OnClick() { }
        protected override void OnKeyDown(KeyEventArgs e) { }
    }

    /// <summary>
    /// Adds the search row at the top of <paramref name="menu"/> (above Now Playing) and wires the
    /// filtering. <paramref name="navStart"/> is the index of the separator before the navigation
    /// rows (Library, Settings, Exit), which stay put while a query is showing.
    /// </summary>
    private void AttachTraySearch(ContextMenu menu, int navStart, IReadOnlyList<GameCardViewModel> games)
    {
        var box = new TextBox { Style = (Style)FindResource("TraySearchBox") };
        // The same size as the rows around it, as a live resource, so the box follows the Text size setting too.
        box.SetResourceReference(Control.FontSizeProperty, "FontSizeBody");
        AutomationProperties.SetName(box, "Filter games");
        var placeholder = new TextBlock
        {
            Text = "Filter games",
            Foreground = (Brush)FindResource("BrushTextMuted"),
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
        };
        placeholder.SetBinding(TextBlock.FontSizeProperty, new Binding(nameof(TextBox.FontSize)) { Source = box });
        placeholder.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TextBox.Text))
        {
            Source = box,
            Converter = EmptyTextToVisibility.Instance,
        });
        var header = new Grid { MinWidth = 200 };
        header.Children.Add(placeholder);
        header.Children.Add(box);

        var row = new TraySearchRow
        {
            Header = header,
            Style = TrayItemStyle,
            Icon = CreateTrayGlyph(Glyphs.Filter, (Brush)FindResource("BrushTextMuted")),
        };
        AutomationProperties.SetName(row, "Filter games");

        // The menu's own rows, and whether each was showing, so an empty query restores them exactly.
        var ownRows = menu.Items.Cast<object>().Take(navStart).OfType<UIElement>()
            .Select(e => (Element: e, Visibility: e.Visibility)).ToList();
        menu.Items.Insert(0, row);
        menu.Items.Insert(1, new Separator());
        var results = new List<UIElement>();
        // The room under a short list of matches, so the rows from Library down stay at the bottom where they were.
        var room = new Separator { Style = (Style)FindResource("TrayFilterRoomStyle"), Visibility = Visibility.Collapsed };
        menu.Items.Insert(menu.Items.IndexOf(ownRows.Count > 0 ? ownRows[^1].Element : menu.Items[1]) + 1, room);
        var below = (UIElement)menu.Items[menu.Items.IndexOf(room) + 1]!;
        double belowTop = 0;
        double TopOfBelow() => below.TranslatePoint(new Point(0, 0), row).Y;

        // The menu is held at the size it has now, before the first letter changes its rows, until it closes.
        void HoldSize()
        {
            if (!menu.IsOpen || !double.IsNaN(menu.Height)) return;
            // In a menu too tall for the screen, the rows below go to its bottom edge, where they end once scrolled to.
            belowTop = TopOfBelow() - (FirstScrollViewer(menu)?.ScrollableHeight ?? 0);
            (menu.Width, menu.Height) = (menu.ActualWidth, menu.ActualHeight);
        }

        // Fills what the matches leave. More matches than the menu has room for scroll.
        void FillRoom()
        {
            if (!menu.IsOpen) return;
            menu.UpdateLayout();
            double spare = belowTop - TopOfBelow();
            if (spare <= 0) return;
            room.Height = spare;
            room.Visibility = Visibility.Visible;
        }

        void ShowQuery(string query)
        {
            foreach (var r in results) menu.Items.Remove(r);
            results.Clear();

            bool searching = query.Trim().Length > 0;
            if (searching) HoldSize();
            room.Visibility = Visibility.Collapsed;
            foreach (var (element, visibility) in ownRows)
            {
                element.Visibility = searching ? Visibility.Collapsed : visibility;
            }
            if (!searching) return;

            var gameMatches = TraySearch.Match(games, g => g.Name, g => g.Category, query, TraySearch.MaxGames);
            var toolMatches = _mainViewModel.Settings.EnableTools && _mainViewModel.Settings.ShowToolsInTray
                ? TraySearch.Match(_mainViewModel.Tools.TrayTools(), t => t.Name, t => t.Category, query, TraySearch.MaxTools)
                : [];

            foreach (var card in gameMatches) results.Add(CreateGameMenuItem(card));
            if (gameMatches.Count > 0 && toolMatches.Count > 0) results.Add(new Separator());
            foreach (var tool in toolMatches) results.Add(CreateToolMenuItem(tool));
            // The last row searches everything for the words: Smart Search when it is on, else Search everything, the
            // window opening with them typed. With no game matching it is the only row, so Enter on "hdr on" or "theme"
            // searches instead of finding nothing.
            if (results.Count > 0) results.Add(new Separator());
            string asked = query.Trim();
            results.Add(new MenuItem
            {
                Header = $"{(_mainViewModel.Settings.AskEnabled ? "Smart Search" : "Search everything")}: \u201C{asked}\u201D",
                Style = TrayItemStyle,
                Command = new RelayCommand(() =>
                {
                    ShowMainWindow();
                    _mainWindow?.Dispatcher.BeginInvoke(() => _mainWindow.OpenAskOrSearch(asked + " "), DispatcherPriority.Input);
                }),
            });

            int at = 2; // after the search row and its separator
            foreach (var r in results)
            {
                // A name wider than the held menu ends in "…".
                if (r is MenuItem { Header: string } item) item.HeaderTemplate = (DataTemplate)FindResource("TrayFilteredRowText");
                menu.Items.Insert(at++, r);
            }
            FillRoom();
        }

        MenuItem? FirstResult() => results.OfType<MenuItem>().FirstOrDefault(m => m.IsEnabled);

        box.TextChanged += (_, _) => ShowQuery(box.Text);

        box.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter:
                    // Launch the top match. With nothing typed, Enter does nothing here.
                    e.Handled = true;
                    if (FirstResult() is { Command: { } command } first && command.CanExecute(null))
                    {
                        menu.IsOpen = false;
                        command.Execute(null);
                    }
                    break;
                case Key.Down:
                    // Into the results, or into the menu's own first row when nothing is typed.
                    // A query with no match leaves only the row that searches everything for it.
                    var target = FirstResult()
                        ?? menu.Items.OfType<MenuItem>().Skip(1).FirstOrDefault(m => m.IsVisible && m.IsEnabled && m.Focusable);
                    if (target != null)
                    {
                        target.Focus();
                        e.Handled = true;
                    }
                    break;
                case Key.Escape when box.Text.Length > 0:
                    // First Esc clears the query; the next one closes the menu as usual.
                    box.Clear();
                    e.Handled = true;
                    break;
            }
        };

        // A letter typed while a row has focus goes to the box, so typing always searches.
        menu.PreviewTextInput += (_, e) =>
        {
            if (box.IsKeyboardFocusWithin || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
            box.Focus();
            box.Text += e.Text;
            box.CaretIndex = box.Text.Length;
            e.Handled = true;
        };

        menu.Opened += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            Keyboard.Focus(box);
        }, DispatcherPriority.Input);

        // Closing always clears the query, so the next open starts from the normal menu.
        menu.Closed += (_, _) =>
        {
            box.Clear();
            menu.ClearValue(FrameworkElement.WidthProperty);
            menu.ClearValue(FrameworkElement.HeightProperty);
        };
    }

    /// <summary>The scroller holding the menu's rows.</summary>
    private static ScrollViewer? FirstScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as ScrollViewer ?? FirstScrollViewer(child)) is { } found) return found;
        }
        return null;
    }

    /// <summary>After the tray menu closes: the rebuild it deferred, if any.</summary>
    private void OnTrayMenuClosed(object? sender, RoutedEventArgs e)
    {
        if (!_trayMenuRebuildPending) return;
        _trayMenuRebuildPending = false;
        Dispatcher.BeginInvoke(UpdateTrayContextMenu, DispatcherPriority.Background);
    }

    private sealed class EmptyTextToVisibility : IValueConverter
    {
        public static readonly EmptyTextToVisibility Instance = new();

        public object Convert(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            string.IsNullOrEmpty(value as string) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
