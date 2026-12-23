#if DEBUG
#pragma warning disable CS8602, CS8604
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TrayTrigger;

/// <summary>
/// Capture and test modes for the tray menu's search row.
///
/// --screenshot-tray-search &lt;query&gt; &lt;out.png&gt; [grouped] [compact] [noicons] [nosearch]: the
/// tray menu's rows, laid out as --screenshot-tray-menu does, with &lt;query&gt; typed into the box
/// ("-" for an empty box). Nothing is saved.
///
/// --test-tray-search &lt;out.txt&gt; [grouped] [compact] [short] (short: a screen the menu has to scroll on): opens the real tray ContextMenu on screen (not from the tray
/// icon, which a test cannot click), types into the box through WPF's text input, and checks
/// what the roadmap's spike asks - opened through the open-tray-menu hotkey's handler: the box holds focus, letters reach it rather than the menu,
/// Space is typed rather than activating a row, the menu stays open, Enter picks the first match
/// (its launch is swapped for a recorder, so no game starts), Esc clears then closes.
/// </summary>
public partial class App
{
    private bool TryHandleTraySearchDevArgs(StartupEventArgs e, int i)
    {
        if (e.Args[i].Equals("--screenshot-tray-search", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
        {
            string query = e.Args[i + 1] == "-" ? string.Empty : e.Args[i + 1];
            string targetPng = e.Args[i + 2];
            var flags = e.Args.Skip(i + 3).Select(a => a.ToLowerInvariant()).ToHashSet();
            _skipSettingsSaveOnExit = true;
            if (_trayIcon == null) InitializeTrayIcon();
            _mainViewModel.Settings.GroupTrayMenuByCategory = flags.Contains("grouped");
            _mainViewModel.Settings.CompactTrayMenu = flags.Contains("compact");
            _mainViewModel.Settings.ShowTrayMenuIcons = !flags.Contains("noicons");
            _mainViewModel.Settings.ShowTraySearch = !flags.Contains("nosearch");
            UpdateTrayContextMenu();

            var trayMenu = _trayIcon.ContextMenu ?? throw new Exception("ContextMenu was null!");
            var box = FindTraySearchBox(trayMenu);
            if (box != null) box.Text = query;

            var items = trayMenu.Items.OfType<UIElement>().ToList();
            trayMenu.Items.Clear();
            var panel = new StackPanel { Width = 300 };
            Grid.SetIsSharedSizeScope(panel, true);
            foreach (var item in items) panel.Children.Add(item);
            var menuBorder = new Border
            {
                Background = (Brush)FindResource("BrushSurface"),
                BorderBrush = (Brush)FindResource("BrushBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Child = panel,
            };
            var window = new Window
            {
                Title = "Tray Menu Preview",
                Background = (Brush)FindResource("BrushBackground"),
                Content = new Border { Padding = new Thickness(20), Child = menuBorder, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left },
            };
            CaptureVisual(window, 380, 640, targetPng);
            ExitApplication();
            return true;
        }

        if (e.Args[i].Equals("--test-tray-search", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
        {
            _mainViewModel.Settings.GroupTrayMenuByCategory = e.Args.Contains("grouped");
            _mainViewModel.Settings.CompactTrayMenu = e.Args.Contains("compact");
            RunTraySearchTest(e.Args[i + 1]);
            return true;
        }

        if (e.Args[i].Equals("--test-tray-fit", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
        {
            RunTrayFitTest(e.Args[i + 1], i + 2 < e.Args.Length ? e.Args[i + 2] : null);
            return true;
        }
        return false;
    }

    /// <summary>
    /// --test-tray-fit &lt;out.txt&gt; [out.png]: opens the real tray menu (through the hotkey's handler, so where a
    /// right-click opens it) with every game listed flat and up to 20 recent games, so it is taller than most screens,
    /// and checks that it stays on the screen, its rows scroll, and Exit TrayTrigger stays in view below them and is
    /// reached and pressed from the keyboard (its exit swapped for a recorder). Nothing is saved.
    /// </summary>
    private void RunTrayFitTest(string outPath, string? pngPath)
    {
        _skipSettingsSaveOnExit = true;
        if (_trayIcon == null) InitializeTrayIcon();
        _mainViewModel.Settings.GroupTrayMenuByCategory = false;
        _mainViewModel.Settings.ShowRecentInTray = true;
        _mainViewModel.Settings.MaxRecentInTray = 20;
        UpdateTrayContextMenu();
        var menu = _trayIcon.ContextMenu as Views.TrayContextMenu ?? throw new Exception("The tray menu is not a TrayContextMenu.");
        var report = new StringBuilder();
        void Check(string what, bool ok, string detail = "") =>
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");

        var exit = (menu.Footer as Panel)?.Children.OfType<Views.TrayFooterMenuItem>().FirstOrDefault();
        Check("Exit TrayTrigger is in the footer, not among the scrolling rows",
            exit != null && (exit.Header as string) == "Exit TrayTrigger"
            && !menu.Items.OfType<MenuItem>().Any(m => (m.Header as string) == "Exit TrayTrigger"));
        var settingsRow = menu.Items.OfType<MenuItem>().LastOrDefault(m => (m.Header as string) == "Settings");
        string? exited = null;

        OnTrayMenuHotkeyTriggered();
        var steps = new Queue<Action>();
        steps.Enqueue(() =>
        {
            Check("the menu opens", menu.IsOpen);
            Check("the menu's height cap is the screen's", menu.Resources["MenuMaxHeight"] is double cap && Math.Abs(cap - TrayMenuMaxHeight()) < 0.5,
                $"cap {menu.Resources["MenuMaxHeight"]}, work area {SystemParameters.WorkArea.Height:0}");
            CheckInView("at full height");
            SaveMenuPicture("");
            // A short screen: the rows have to scroll, and Exit must stay in view.
            menu.Resources["MenuMaxHeight"] = 360.0;
        });
        steps.Enqueue(() =>
        {
            var viewer = FindVisualChild<ScrollViewer>(menu);
            Check("on a short screen the rows scroll", viewer != null && viewer.ScrollableHeight > 0,
                $"{menu.Items.Count} rows, scrollable {viewer?.ScrollableHeight:0}, menu {menu.ActualHeight:0} tall");
            CheckInView("on a short screen");
            SaveMenuPicture("-short");
            settingsRow?.Focus();
        });

        void CheckInView(string when)
        {
            // In screen units: the menu's corner sits on the tray icon, so its bottom is over the taskbar, as ever.
            var dpi = VisualTreeHelper.GetDpi(menu);
            double Y(Visual v, double y) => v.PointToScreen(new Point(0, y)).Y / dpi.DpiScaleY;
            double top = Y(menu, 0), bottom = Y(menu, menu.ActualHeight), screen = SystemParameters.PrimaryScreenHeight;
            Check($"the menu is on the screen {when}", top >= -1 && bottom <= screen + 1,
                $"menu {top:0}-{bottom:0} ({menu.ActualHeight:0} tall), screen 0-{screen:0}");
            if (exit == null) return;
            double exitTop = Y(exit, 0), exitBottom = Y(exit, exit.ActualHeight);
            Check($"Exit TrayTrigger is in view at the bottom {when}", exit.IsVisible && exitTop >= top && exitBottom <= bottom + 1 && bottom - exitBottom < 16,
                $"exit {exitTop:0}-{exitBottom:0}");
        }

        void SaveMenuPicture(string suffix)
        {
            if (pngPath == null) return;
            var dpi = VisualTreeHelper.GetDpi(menu);
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(menu.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(menu);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using var file = File.Create(Path.ChangeExtension(pngPath, null) + suffix + ".png");
            encoder.Save(file);
        }
        steps.Enqueue(() => SendTestKey(Key.Down));
        steps.Enqueue(() =>
        {
            Check("Down from Settings reaches Exit TrayTrigger", Keyboard.FocusedElement == exit && exit!.IsHighlighted,
                $"focused: {(Keyboard.FocusedElement as MenuItem)?.Header ?? Keyboard.FocusedElement?.GetType().Name}");
            SendTestKey(Key.Up);
        });
        steps.Enqueue(() =>
        {
            Check("Up from Exit TrayTrigger goes back to Settings", Keyboard.FocusedElement == settingsRow && !exit!.IsHighlighted,
                $"focused: {(Keyboard.FocusedElement as MenuItem)?.Header ?? Keyboard.FocusedElement?.GetType().Name}");
            exit!.Command = new ViewModels.RelayCommand(() => exited = "pressed");
            exit.Focus();
        });
        steps.Enqueue(() => SendTestKey(Key.Enter));
        steps.Enqueue(() =>
            Check("Enter on Exit TrayTrigger presses it and closes the menu", exited != null && !menu.IsOpen,
                $"pressed: {exited ?? "no"}, open: {menu.IsOpen}"));

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            if (steps.Count == 0)
            {
                timer.Stop();
                menu.IsOpen = false;
                File.WriteAllText(outPath, report.ToString());
                Console.WriteLine(report.ToString());
                ExitApplication();
                return;
            }
            try { steps.Dequeue()(); }
            catch (Exception ex) { report.AppendLine("ERROR " + ex.Message); }
        };
        timer.Start();
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int c = 0; c < VisualTreeHelper.GetChildrenCount(parent); c++)
        {
            var child = VisualTreeHelper.GetChild(parent, c);
            if (child is T found) return found;
            if (FindVisualChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    private static TextBox? FindTraySearchBox(ContextMenu menu) =>
        menu.Items.OfType<MenuItem>().Select(m => m.Header).OfType<Grid>()
            .SelectMany(g => g.Children.OfType<TextBox>()).FirstOrDefault();

    private void RunTraySearchTest(string outPath)
    {
        _skipSettingsSaveOnExit = true;
        if (_trayIcon == null) InitializeTrayIcon();
        _mainViewModel.Settings.ShowTraySearch = true;
        UpdateTrayContextMenu();
        var menu = _trayIcon.ContextMenu ?? throw new Exception("No tray menu.");
        var box = FindTraySearchBox(menu) ?? throw new Exception("No search box in the tray menu.");
        var report = new StringBuilder();
        void Check(string what, bool ok, string detail = "")
        {
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
        }

        var firstGame = _mainViewModel.Games.Where(g => !g.Game.IsHidden).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        string query = firstGame == null ? "a" : firstGame.Name[..Math.Min(3, firstGame.Name.Length)].ToLowerInvariant();

        int ownRowsBefore = menu.Items.Count;
        // Opened the way the open-tray-menu hotkey opens it (the key itself is global to Windows).
        OnTrayMenuHotkeyTriggered();

        void Type(string text) =>
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, Keyboard.FocusedElement ?? box, text));

        var steps = new Queue<Action>();
        steps.Enqueue(() =>
        {
            Check("the tray menu hotkey opens the menu", menu.IsOpen);
            if (TryGetTrayAnchor(out var anchor))
            {
                // Where a right-click on the icon would put it: a corner of the menu at the icon's centre.
                double cx = (anchor.Left + anchor.Right) / 2.0, cy = (anchor.Top + anchor.Bottom) / 2.0;
                var topLeft = menu.PointToScreen(new Point(0, 0));
                var bottomRight = menu.PointToScreen(new Point(menu.ActualWidth, menu.ActualHeight));
                bool cornerAtIcon = (Math.Abs(topLeft.Y - cy) <= 2 || Math.Abs(bottomRight.Y - cy) <= 2)
                    && topLeft.X - 2 <= cx && cx <= bottomRight.X + 2;
                Check("the menu opens where a right-click on the icon opens it", cornerAtIcon,
                    $"icon centre {cx:0},{cy:0}; menu {topLeft.X:0},{topLeft.Y:0}-{bottomRight.X:0},{bottomRight.Y:0}");
            }
            else Check("the tray icon's position is known", false);
            Check("box has keyboard focus when the menu opens", box.IsKeyboardFocused,
                $"focused: {Keyboard.FocusedElement?.GetType().Name}");
        });
        // Filtering moves nothing: the menu, the box and the rows at the bottom stay where they opened.
        string Places()
        {
            string At(FrameworkElement e) => $"{e.PointToScreen(new Point(0, 0)):0},{e.ActualWidth:0}x{e.ActualHeight:0}";
            return $"menu {At(menu)}; box {box.PointToScreen(new Point(0, 0)):0}; exit {At((FrameworkElement)((Views.TrayContextMenu)menu).Footer!)}";
        }
        string LibraryRow() => menu.Items.OfType<MenuItem>().First(m => m.Header as string == "Library") is var row ? $"{row.PointToScreen(new Point(0, 0)).Y:0}" : "";
        string opened = "", libraryAt = "";
        if (Environment.GetCommandLineArgs().Contains("short")) steps.Enqueue(() => menu.Resources["MenuMaxHeight"] = 420.0);
        steps.Enqueue(() =>
        {
            opened = Places();
            // Where Library is with the rows scrolled to their end, which is where it is when they all fit.
            var rows = FirstScrollViewer(menu)!;
            rows.ScrollToEnd();
            menu.UpdateLayout();
            libraryAt = LibraryRow();
            rows.ScrollToHome();
            menu.UpdateLayout();
        });
        foreach (string typed in new[] { query[..1], query, "zzqq", "a", new string('w', 60), "" })
        {
            steps.Enqueue(() => box.Text = typed);
            if (typed.Length is 3 or 60) steps.Enqueue(() =>
            {
                var dpi = VisualTreeHelper.GetDpi(menu);
                var picture = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(menu.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                picture.Render(menu);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(picture));
                using var file = File.Create($"{outPath}-{typed.Length}.png");
                encoder.Save(file);
            });
            steps.Enqueue(() =>
            {
                Check($"nothing moves with \"{typed}\" in the box", Places() == opened, Places() == opened ? opened : $"opened {opened}; now {Places()}");
                double scrolls = FirstScrollViewer(menu)!.ScrollableHeight;
                // More matches than the menu has room for scroll, and take Library with them.
                Check("  Library stays where it was", LibraryRow() == libraryAt || scrolls > 0, $"{libraryAt} -> {LibraryRow()}; rows scroll: {scrolls:0}");
            });
        }
        steps.Enqueue(() =>
        {
            menu.Placement = PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = 200;
            menu.VerticalOffset = 200;
        });
        steps.Enqueue(() => Type(query));
        steps.Enqueue(() =>
        {
            Check($"typed \"{query}\" reaches the box", box.Text == query, $"box: \"{box.Text}\"");
            Check("menu stays open while typing", menu.IsOpen);
            var visibleRows = menu.Items.OfType<MenuItem>().Where(m => m.IsVisible).Select(m => m.Header?.ToString()).ToList();
            Check("results replace the normal rows", visibleRows.Count > 1 && visibleRows.Contains(firstGame?.Name),
                $"visible: {string.Join(" | ", visibleRows.Skip(1).Take(6))}");
        });
        // The synthesized key press produces its own text input, as a real one does.
        steps.Enqueue(() => { Keyboard.Focus(box); SendTestKey(Key.Space); });
        steps.Enqueue(() =>
        {
            Check("Space is typed into the box, the menu stays open", box.Text == query + " " && menu.IsOpen, $"box: \"{box.Text}\", open: {menu.IsOpen}");
            box.Text = query;
        });
        steps.Enqueue(() => { Keyboard.Focus(box); SendTestKey(Key.Down); });
        steps.Enqueue(() =>
        {
            var focused = Keyboard.FocusedElement as MenuItem;
            Check("Down moves from the box to the first result", focused != null && (focused.Header as string) == firstGame?.Name,
                $"focused: {(focused?.Header as string) ?? Keyboard.FocusedElement?.GetType().Name}");
            Keyboard.Focus(box);
        });
        string? launched = null;
        string hotkeyPlacementBefore = "";
        static string DescribePlacement(ContextMenu m) =>
            $"{m.Placement}, target {m.PlacementTarget?.GetType().Name ?? "none"}, rect {m.PlacementRectangle}, offset {m.HorizontalOffset},{m.VerticalOffset}";
        steps.Enqueue(() =>
        {
            // Swap the result rows' launch for a recorder, then press Enter in the box.
            foreach (var item in menu.Items.OfType<MenuItem>().Where(m => m.IsVisible && m.Command != null && m.Header is string))
            {
                string name = (string)item.Header;
                item.Command = new ViewModels.RelayCommand(() => launched = name);
            }
            Keyboard.Focus(box);
            SendTestKey(Key.Enter);
        });
        steps.Enqueue(() =>
        {
            Check("Enter launches the first match and closes the menu", launched == firstGame?.Name && !menu.IsOpen,
                $"launched: {launched ?? "nothing"}, open: {menu.IsOpen}");
            Check("closing clears the query and restores the menu", box.Text.Length == 0 && menu.Items.Count == ownRowsBefore,
                $"box: \"{box.Text}\", rows {menu.Items.Count} of {ownRowsBefore}");
            menu.IsOpen = true;
        });
        steps.Enqueue(() => Type("zzqq"));
        steps.Enqueue(() =>
        {
            // No game matches: the one row left searches everything for the words (Smart Search when it is on).
            var left = menu.Items.OfType<MenuItem>().Skip(1).TakeWhile(m => (m.Header as string) != "Library").Where(m => m.IsVisible).Select(m => m.Header as string).ToList();
            Check("no match leaves only the row that searches everything", left.Count == 1 && left[0]?.EndsWith("\u201Czzqq\u201D") == true,
                $"visible: {string.Join(" | ", left)}");
            Keyboard.Focus(box);
            SendTestKey(Key.Escape);
        });
        steps.Enqueue(() =>
        {
            Check("first Esc clears the query, menu stays open", box.Text.Length == 0 && menu.IsOpen, $"box: \"{box.Text}\", open: {menu.IsOpen}");
            Keyboard.Focus(box);
            SendTestKey(Key.Escape);
        });
        steps.Enqueue(() =>
        {
            Check("second Esc closes the menu", !menu.IsOpen);
            // A closed menu may be rebuilt at any time (poster loads, sessions), so pick up the
            // one the tray icon has now before the next check.
            menu = _trayIcon.ContextMenu;
            box = FindTraySearchBox(menu)!;
            menu.Placement = PlacementMode.AbsolutePoint;
            menu.HorizontalOffset = 200;
            menu.VerticalOffset = 200;
            menu.IsOpen = true;
        });
        steps.Enqueue(() =>
        {
            Keyboard.Focus(box);
            Type(query);
            UpdateTrayContextMenu(); // a library or session update arriving mid-search
        });
        steps.Enqueue(() =>
        {
            Check("an update while open leaves the menu and the query alone",
                ReferenceEquals(_trayIcon.ContextMenu, menu) && menu.IsOpen && box.Text == query,
                $"same menu: {ReferenceEquals(_trayIcon.ContextMenu, menu)}, box: \"{box.Text}\"");
            menu.IsOpen = false;
        });
        steps.Enqueue(() =>
        {
            Check("the deferred rebuild runs once the menu closes", !ReferenceEquals(_trayIcon.ContextMenu, menu));
            menu = _trayIcon.ContextMenu;
            hotkeyPlacementBefore = DescribePlacement(menu);
            OnTrayMenuHotkeyTriggered();
        });
        steps.Enqueue(() =>
        {
            bool opened = menu.IsOpen;
            OnTrayMenuHotkeyTriggered();
            Check("pressing the tray menu hotkey again closes the menu", opened && !menu.IsOpen,
                $"opened: {opened}, open after second press: {menu.IsOpen}");
        });
        steps.Enqueue(() =>
        {
            // The right-click shares the menu, so the hotkey's placement must not outlive it.
            string after = DescribePlacement(menu);
            Check("closing puts the right-click's placement back", after == hotkeyPlacementBefore,
                $"before: {hotkeyPlacementBefore}; after: {after}");
        });

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += (_, _) =>
        {
            if (steps.Count == 0)
            {
                timer.Stop();
                File.WriteAllText(outPath, report.ToString());
                Console.WriteLine(report.ToString());
                ExitApplication();
                return;
            }
            try { steps.Dequeue()(); }
            catch (Exception ex) { report.AppendLine("ERROR " + ex.Message); }
        };
        timer.Start();
    }
}
#endif
