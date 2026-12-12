#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// --test-fullscreen &lt;out.txt&gt;: turns the full-screen Library on with the controller's View button (a made-up
/// reading), lists what it changed (the window, the sidebar, the Library's header, the view, the text size) and saves a
/// picture of it beside out.txt, then turns it off with View again and lists that all of it went back, the saved
/// window placement and view included. F11 is tried the same way, and Esc step by step. Settings are put back as they were.
/// </summary>
public partial class App
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] keys);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    private void RunFullScreenCheck(string outPath)
    {
        _skipSettingsSaveOnExit = true;
        var report = new StringBuilder();
        string settingsFile = Path.Combine(_storageService.BaseDirectory, "settings.json");
        string gamesFile = Path.Combine(_storageService.BaseDirectory, "games.json");
        // The settings and the library (a collection is added below) are put back as they were.
        var settingsBefore = new[] { settingsFile, settingsFile + ".bak", gamesFile, gamesFile + ".bak" }
            .ToDictionary(f => f, f => File.Exists(f) ? File.ReadAllBytes(f) : null);
        List<GameCardViewModel>? collected = null;
        var window = _mainWindow!;
        var main = _mainViewModel!;
        var settings = main.SettingsVM.Settings;
        PadState pad = default;
        GamepadNavigator.IgnoreRealControllers = true;
        var navigator = new GamepadNavigator(main, () => pad);
        var heard = new List<PadSound>();
        navigator.PlaySound = heard.Add;
        bool soundsBefore = settings.ControllerSounds;
        try
        {
            window.WindowState = WindowState.Normal;
            window.Show();
            window.Activate();
            window.Width = 1200;
            window.Height = 760;
            main.CurrentSection = NavSection.Library;
            main.SettingsVM.LibraryViewMode = SettingsViewModel.ViewModePosterGrid;
            // A collection, as most libraries have one, so the tab row shares its width between two strips.
            var cards = main.FilteredGames.Cast<GameCardViewModel>().Take(2).ToList();
            if (!main.Library.HasCollections && cards.Count > 0)
            {
                main.Library.ApplyCollections(cards, new[] { "Multiplayer" }, Array.Empty<string>());
                collected = cards;
            }
            Settle(window);
            int Relayouts(int ms)
            {
                int count = 0;
                // A strip's width or its arrows changing. Past 300 it is a loop: the row is hidden to end it, so the
                // check can finish and say so instead of hanging.
                ScrollChangedEventHandler counter = (_, e) =>
                {
                    if (e.ExtentWidthChange == 0 && e.ViewportWidthChange == 0) return;
                    if (++count == 300) window.LibraryPage.TabRow.Visibility = Visibility.Collapsed;
                };
                window.LibraryPage.TabRow.AddHandler(ScrollViewer.ScrollChangedEvent, counter);
                PumpDispatcher(TimeSpan.FromMilliseconds(ms));
                window.LibraryPage.TabRow.RemoveHandler(ScrollViewer.ScrollChangedEvent, counter);
                return count;
            }
            report.AppendLine($"collections {main.Library.CollectionTabs.Count}; tab row width changes at rest: {Relayouts(1500)}");
            File.WriteAllText(outPath, report.ToString());
            var sidebar = FindVisualChildren<Border>(window).First(b => b.Width > 0 && Grid.GetColumn(b) == 0 && b.Parent == window.Content);
            string State() =>
                $"window {window.WindowState}/{window.WindowStyle}/{window.ResizeMode} {window.ActualWidth:F0}x{window.ActualHeight:F0}, " +
                $"sidebar {(sidebar.IsVisible ? "shown" : "hidden")}, header {(window.LibraryPage.FindName("LibraryAddGame") is UIElement h ? h.IsVisible.ToString() : HeaderShown(window))}, " +
                $"view {main.SettingsVM.LibraryViewMode} (saved {settings.LibraryViewMode}), body text {Current.Resources["FontSizeBody"]}, " +
                $"saved placement {settings.MainWindowWidth:F0}x{settings.MainWindowHeight:F0} max {settings.MainWindowMaximized}, " +
                $"controller reading {main.IsFullScreenLibrary || main.SettingsVM.ControllerNavigation}";
            string placementBefore = $"{settings.MainWindowLeft:F0},{settings.MainWindowTop:F0} {settings.MainWindowWidth:F0}x{settings.MainWindowHeight:F0} max {settings.MainWindowMaximized}";
            report.AppendLine($"before: {State()}");

            void Press(ushort buttons)
            {
                // Never a press that would start a game or a tool: A on Play or Launch, or X anywhere but the search keyboard.
                // It stops the whole check, as what comes after would press from the wrong place too.
                if (!window.LibraryPage.SearchKeyboard.IsOpen && (buttons == XInputReader.X
                    || (buttons == XInputReader.A && window.LibraryPage.IsInShowcaseActions(Keyboard.FocusedElement as DependencyObject))))
                    throw new InvalidOperationException("this press would have started something; nothing was pressed");
                File.WriteAllText(outPath, report + $"(pressing 0x{buttons:X} on {Keyboard.FocusedElement}, {(Keyboard.FocusedElement as FrameworkElement)?.Name})"); // what it had got to, if it hangs
                pad = new PadState(buttons, 0, 0);
                navigator.Tick();
                Settle(window);
                pad = default;
                navigator.Tick();
                Settle(window);
            }
            window.LibraryPage.FocusGames();
            Settle(window);
            navigator.Tick(); // the first reading only sets where it starts from
            // Desktop mode makes the controller's sounds too, and View is heard each way.
            settings.ControllerSounds = true;
            Press(XInputReader.DPadRight);
            report.AppendLine($"  sound of Right in Desktop mode: {string.Join(",", heard)} (should be Move)");
            heard.Clear();
            Press(XInputReader.Back); // View on an Xbox controller, Create on a PlayStation one
            PumpDispatcher(TimeSpan.FromMilliseconds(500));
            report.AppendLine($"  sound of View, on: {string.Join(",", heard)} (should be Select)");
            report.AppendLine($"View: full screen {main.IsFullScreenLibrary}: {State()}");
            report.AppendLine($"  focus on a game: {window.LibraryPage.IsGameFocused(Keyboard.FocusedElement as DependencyObject)}");
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".png"));

            // A top-row card zoomed as the pointer does it (1.05): it must stay inside the games' scroll area, not be cut at its top.
            if (FindVisualChildren<Border>(window.LibraryPage).FirstOrDefault(b => b.Name == "CardBorder" && b.IsVisible) is { } zoomed
                && zoomed.RenderTransform is ScaleTransform)
            {
                // The card's own transform is frozen by its template: a stand-in at the zoom's size, then the original back.
                var scroller = window.LibraryPage.CardScroller;
                var original = zoomed.RenderTransform;
                zoomed.RenderTransform = new ScaleTransform(1.05, 1.05);
                Settle(window);
                var box = zoomed.TransformToAncestor(scroller).TransformBounds(new Rect(zoomed.RenderSize));
                report.AppendLine($"  zoomed top-row card: top {box.Top:F1} (should be 0 or more, else it is cut)");
                zoomed.RenderTransform = original;
            }

            // The game's right-click menu, opened with Menu: it must fit without scrolling, with room to spare for a 1080p TV
            // at 150% (720 tall).
            window.LibraryPage.FocusGames();
            Settle(window);
            var gameMenu = (ContextMenu)window.LibraryPage.FindResource("GameItemContextMenu");
            Press(XInputReader.Start);
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            if (gameMenu.IsOpen && FindVisualChildren<ScrollViewer>(gameMenu).FirstOrDefault() is { } menuScroll)
                report.AppendLine($"  game menu: {menuScroll.ExtentHeight:F0} tall, room for {menuScroll.MaxHeight:F0}, scrolls {menuScroll.ScrollableHeight > 0.5} (should be False)");
            else report.AppendLine($"  game menu: open {gameMenu.IsOpen}");
            gameMenu.IsOpen = false;
            Settle(window);

            // Every game is in the strip, and a big library still opens and moves along quickly.
            var strip = main.Library.Showcase;
            report.AppendLine($"  strip: {strip.Strip.OfType<GameCardViewModel>().Count()} of {main.FilteredGames.Cast<object>().Count()} games, '{strip.StripLabel}'");
            var pace = System.Diagnostics.Stopwatch.StartNew();
            main.IsFullScreenLibrary = false;
            Settle(window);
            pace.Restart();
            main.IsFullScreenLibrary = true;
            Settle(window);
            report.AppendLine($"  Fullscreen mode on again: {pace.ElapsedMilliseconds} ms");
            window.LibraryPage.FocusGames(strip.Strip.OfType<GameCardViewModel>().First());
            Settle(window);
            pace.Restart();
            for (int i = 0; i < 10; i++) Press(XInputReader.DPadRight);
            report.AppendLine($"  ten to the right: {pace.ElapsedMilliseconds} ms, on game {strip.Strip.IndexOf(strip.Current!) + 1}");
            // The ends, over tiles that don't exist yet, and the arrow at the strip's end.
            var strips = window.LibraryPage.ShowcaseItems;
            void StripKey(Key key)
            {
                (Keyboard.FocusedElement as UIElement)?.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Settle(window);
                var on = Keyboard.FocusedElement as FrameworkElement;
                double x = on?.TranslatePoint(new Point(0, 0), strips).X ?? -1;
                report.AppendLine($"  {key}: item {strips.Items.IndexOf(on?.DataContext) + 1} of {strips.Items.Count}, all of it on screen {on != null && x >= 0 && x + on.ActualWidth <= strips.ActualWidth}");
            }
            StripKey(Key.End);
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".end.png"));
            StripKey(Key.Left);
            StripKey(Key.Home);
            StripKey(Key.Right);
            int made = Enumerable.Range(0, strips.Items.Count).Count(i => strips.ItemContainerGenerator.ContainerFromIndex(i) != null);
            report.AppendLine($"  tiles made: {made} of {strips.Items.Count}");
            var stripScroller = FindVisualChildren<ScrollViewer>(strips).First();
            foreach (var arrow in FindVisualChildren<System.Windows.Controls.Primitives.RepeatButton>(stripScroller).Reverse())
            {
                arrow.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Settle(window);
                report.AppendLine($"  arrow '{System.Windows.Automation.AutomationProperties.GetName(arrow)}': at {stripScroller.HorizontalOffset:0} of {stripScroller.ScrollableWidth:0}, view {stripScroller.ViewportWidth:0}");
            }

            // The controller's sounds: what each press is heard as, and that a press that does nothing isn't heard.
            void Heard(string label, ushort buttons, string expected, Action? then = null)
            {
                heard.Clear();
                Press(buttons);
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                string got = heard.Count == 0 ? "none" : string.Join(",", heard);
                report.AppendLine($"  sound {(got == expected ? "ok  " : "WRONG")} {label}: {got}{(got == expected ? "" : $" (should be {expected})")}");
                then?.Invoke();
            }
            settings.ControllerSounds = true;
            window.LibraryPage.FocusGames(main.Library.Showcase.Strip.OfType<GameCardViewModel>().First());
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            Heard("Left at the start of the strip", XInputReader.DPadLeft, "none");
            Heard("Right", XInputReader.DPadRight, "Move");
            Heard("Left", XInputReader.DPadLeft, "Move");
            Heard("Down, nothing below", XInputReader.DPadDown, "none");
            Heard("B on a game, nothing to close", XInputReader.B, "none");
            Heard("Up to Play", XInputReader.DPadUp, "Move");
            Heard("B back to the games", XInputReader.B, "Back");
            Heard("RB", XInputReader.RightShoulder, "Move");
            Heard("LB", XInputReader.LeftShoulder, "Move");
            string Tabs() => $"collection '{main.Library.SelectedCollection}', on a game {window.LibraryPage.IsGameFocused(Keyboard.FocusedElement as DependencyObject)}, current {main.Library.Showcase.Current?.Name}, {main.Library.Showcase.Strip.Count} in the strip";
            // Ctrl is set held for this thread only, so nothing is sent to Windows.
            void Chord(string label, Key key, params int[] held)
            {
                var keys = new byte[256];
                GetKeyboardState(keys);
                foreach (int k in held) keys[k] = 0x80;
                SetKeyboardState(keys);
                var source = PresentationSource.FromVisual(window)!;
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                foreach (int k in held) keys[k] = 0;
                SetKeyboardState(keys);
                PumpDispatcher(TimeSpan.FromMilliseconds(500));
                report.AppendLine($"  {label}: tab '{main.SelectedCategory}', {Tabs()}");
            }
            const int ctrl = 0xA2, shift = 0xA0; // the left ones: WPF asks for left and right apart
            if (main.Library.CanStepCollections)
            {
                Heard("LT at the first collection", XInputReader.LeftTrigger, "none");
                Heard("RT", XInputReader.RightTrigger, "Move");
                report.AppendLine($"  after RT: {Tabs()}");
                Heard("LT", XInputReader.LeftTrigger, "Move");
                report.AppendLine($"  after LT: {Tabs()}");
                // The same from the keyboard.
                Chord("Ctrl+Page Down", Key.PageDown, ctrl);
                Chord("Ctrl+Page Up", Key.PageUp, ctrl);
                Chord("Page Down alone", Key.PageDown);
                Chord("Ctrl+Tab", Key.Tab, ctrl);
                Chord("Ctrl+Shift+Tab", Key.Tab, ctrl, shift);
            }
            Heard("Menu", XInputReader.Start, "Select");
            Heard("Down in the menu", XInputReader.DPadDown, "Move");
            Heard("B closes the menu", XInputReader.B, "Back");
            Heard("Y opens search", XInputReader.Y, "Select");
            // The controller's keyboard: it opens with the search, types, and B goes to the games found.
            var keys = window.LibraryPage.SearchKeyboard;
            string Typed() => $"keyboard open {keys.IsOpen}, search '{main.SearchText}', in the box {window.LibraryPage.IsInSearchBox(Keyboard.FocusedElement as DependencyObject)}, on a game {window.LibraryPage.IsGameFocused(Keyboard.FocusedElement as DependencyObject)}";
            report.AppendLine($"  after Y: {Typed()} (should be open, in the box)");
            Heard("A types g", XInputReader.A, "Select");
            report.AppendLine($"  after A: {Typed()} (should be 'g')");
            Heard("X takes it away", XInputReader.X, "Select");
            Heard("X with nothing left", XInputReader.X, "none");
            Heard("Up twice, 1", XInputReader.DPadUp, "Move");
            Heard("Left on the keyboard", XInputReader.DPadLeft, "Move");
            Heard("Left on the keyboard", XInputReader.DPadLeft, "Move");
            Heard("A types e", XInputReader.A, "Select");
            Heard("Y is a space", XInputReader.Y, "Select");
            Heard("X takes the space away", XInputReader.X, "Select");
            report.AppendLine($"  typed: {Typed()} (should be 'e')");
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".keyboard.png"));
            Heard("B closes the keyboard", XInputReader.B, "Back");
            report.AppendLine($"  after B: {Typed()} (should be closed, 'e', in the box)");
            Heard("B to the games found", XInputReader.B, "Back");
            report.AppendLine($"  after B again: {Typed()} (should be closed, 'e', on a game)");
            Heard("Up to Play", XInputReader.DPadUp, "Move");
            Heard("Up to the search box", XInputReader.DPadUp, "Move");
            report.AppendLine($"  after Up twice: {Typed()} (should be closed, in the box)");
            Heard("A on the box opens it again", XInputReader.A, "Select");
            report.AppendLine($"  after A on the box: {Typed()} (should be open)");
            foreach (string _ in new[] { "z row", "Space" }) Press(XInputReader.DPadDown);
            Heard("Down from the bottom row", XInputReader.DPadDown, "Move");
            report.AppendLine($"  after Down: {Typed()} (should be closed, 'e', on a game)");
            Heard("Y closes search", XInputReader.Y, "Back");
            report.AppendLine($"  after Y closes it: {Typed()} (should be closed, '', on a game)");
            window.LibraryPage.FullScreenSearchButton.Focus();
            Heard("A on the Search button", XInputReader.A, "Select");
            report.AppendLine($"  after A on Search: {Typed()} (should be open, in the box)");
            // Up out of the keyboard with nothing typed, along to Filters, its list opened and closed: the bar stays.
            foreach (string _ in new[] { "q row", "1 row" }) Press(XInputReader.DPadUp);
            Heard("Up from the top row", XInputReader.DPadUp, "Move");
            report.AppendLine($"  after Up: {Typed()} (should be closed, in the box)");
            var filters = window.LibraryPage.LibraryFilterButton;
            int rights = 0;
            while (!filters.IsKeyboardFocused && rights < 8)
            {
                Press(XInputReader.DPadRight);
                rights++;
                report.AppendLine($"    right: {Keyboard.FocusedElement?.GetType().Name} {System.Windows.Automation.AutomationProperties.GetName((DependencyObject?)Keyboard.FocusedElement ?? window)}");
            }
            report.AppendLine($"  on Filters: {filters.IsKeyboardFocused} after {rights} to the right (should be True)");
            Press(XInputReader.A);
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            report.AppendLine($"  Filters open: {window.LibraryPage.IsFilterFlyoutOpen} (should be True)");
            Press(XInputReader.B);
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            report.AppendLine($"  Filters closed: open {window.LibraryPage.IsFilterFlyoutOpen}, on Filters {filters.IsKeyboardFocused}, bar shown {window.LibraryPage.IsFullScreenSearchOpen} (should be False, True, True)");
            for (int left = 0; left < 8 && !window.LibraryPage.IsInSearchBox(Keyboard.FocusedElement as DependencyObject); left++)
            {
                Press(XInputReader.DPadLeft);
                report.AppendLine($"    left: {Keyboard.FocusedElement?.GetType().Name} {System.Windows.Automation.AutomationProperties.GetName((DependencyObject?)Keyboard.FocusedElement ?? window)}");
            }
            Press(XInputReader.A);
            report.AppendLine($"  back to the box, A: {Typed()} (should be open, in the box)");
            InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, Environment.TickCount, Key.H) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            report.AppendLine($"  after a real key: {Typed()} (should be closed, in the box)");
            Press(XInputReader.Y);
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            window.LibraryPage.FocusGames();
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            main.Library.Showcase.OpenGridCommand.Execute(null);
            PumpDispatcher(TimeSpan.FromMilliseconds(600));
            Press(XInputReader.Y);
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            report.AppendLine($"  Y in the grid: {Typed()} (should be open, in the box)");
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".keyboardgrid.png"));
            Press(XInputReader.B);
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            Press(XInputReader.B);
            PumpDispatcher(TimeSpan.FromMilliseconds(600));
            window.LibraryPage.FocusGames();
            PumpDispatcher(TimeSpan.FromMilliseconds(300));
            settings.ControllerSounds = false;
            Heard("Right, turned off in Settings", XInputReader.DPadRight, "none");
            settings.ControllerSounds = true;
            heard.Clear();
            foreach (var sound in Enum.GetValues<PadSound>())
            {
                var took = System.Diagnostics.Stopwatch.StartNew();
                bool played = ControllerSounds.PlayNow(sound);
                report.AppendLine($"  Windows plays {sound}: {played} (should be True), started in {took.ElapsedMilliseconds} ms");
                PumpDispatcher(TimeSpan.FromMilliseconds(400));
            }

            // Game Details from the full-screen Library: a card with no title bar over the Library dimmed behind it.
            window.LibraryPage.FocusGames();
            Settle(window);
            var shot = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            shot.Tick += (_, _) =>
            {
                var details = Current.Windows.OfType<GameDetailsDialog>().FirstOrDefault();
                if (details == null) return; // not open yet: the next tick looks again
                shot.Stop();
                report.AppendLine($"  Game Details: {details?.WindowStyle}/{details?.ResizeMode}, border {details?.BorderThickness}, Library dimmed {window.DialogDim.IsVisible}");
                CaptureScreen(window, Path.ChangeExtension(outPath, ".details.png"));
                details?.Close();
            };
            shot.Start();
            Press(XInputReader.A);
            PumpDispatcher(TimeSpan.FromSeconds(4), () => !shot.IsEnabled && !Current.Windows.OfType<GameDetailsDialog>().Any());
            report.AppendLine($"  closed: Library dimmed {window.DialogDim.IsVisible}");
            report.AppendLine($"  sound of A on a game: {string.Join(",", heard)} (should be Select)");

            // Another page leaves it (the Library's view stays a desktop page's business).
            main.CurrentSection = NavSection.Settings;
            Settle(window);
            report.AppendLine($"Settings page: full screen {main.IsFullScreenLibrary}: {State()}");
            main.CurrentSection = NavSection.Library;
            Settle(window);

            // Held, so the key repeats: it goes on once.
            if (Keyboard.FocusedElement == null) window.Focus();
            var f11 = PresentationSource.FromVisual(window)!;
            foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
                InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, f11, Environment.TickCount, Key.F11) { RoutedEvent = routed });
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            report.AppendLine($"F11, held: full screen {main.IsFullScreenLibrary} (should be True)");

            // Esc, as the keyboard sends it: each press closes one thing, and only with nothing left does it leave.
            void Esc(string step)
            {
                var source = PresentationSource.FromVisual(window)!;
                foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
                    InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Escape) { RoutedEvent = routed });
                PumpDispatcher(TimeSpan.FromMilliseconds(400));
                report.AppendLine($"  Esc {step}: full screen {main.IsFullScreenLibrary}, search open {window.LibraryPage.IsFullScreenSearchOpen} '{main.SearchText}', view {main.SettingsVM.ShownViewMode}");
                File.WriteAllText(outPath, report.ToString());
            }
            window.LibraryPage.FocusGames();
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            // The focus look on a poster, with Windows' focus rectangles forced on: no dotted line around the accent border.
            var always = typeof(KeyboardNavigation).GetProperty("AlwaysShowFocusVisual", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            object? alwaysBefore = always?.GetValue(null);
            always?.SetValue(null, true);
            window.LibraryPage.FocusTopBar(null);
            window.LibraryPage.FocusGames();
            Settle(window);
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".focus.png"));
            main.Library.Showcase.OpenGridCommand.Execute(null);
            PumpDispatcher(TimeSpan.FromMilliseconds(600));
            SaveWindowContentPng(window, Path.ChangeExtension(outPath, ".focusgrid.png"));
            always?.SetValue(null, alwaysBefore);
            // A press for a tab or collection that isn't there: focus stays on the game it is on.
            foreach (string _ in new[] { "second", "third" }) Press(XInputReader.DPadRight);
            string OnGame() => (Keyboard.FocusedElement as FrameworkElement)?.DataContext is GameCardViewModel on ? on.Name : "no game";
            string stays = OnGame();
            void Stays(string label, Action press)
            {
                press();
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                report.AppendLine($"  {(OnGame() == stays ? "ok  " : "WRONG")} {label}, none that way: on {OnGame()} (should be {stays})");
                File.WriteAllText(outPath, report.ToString());
            }
            Stays("LB", () => Press(XInputReader.LeftShoulder));
            Stays("LT", () => Press(XInputReader.LeftTrigger));
            Stays("Ctrl+Shift+Tab", () => Chord("Ctrl+Shift+Tab", Key.Tab, ctrl, shift));
            Stays("Ctrl+Page Up", () => Chord("Ctrl+Page Up", Key.PageUp, ctrl));
            Esc("in the grid of all games (should go back to the Showcase)");
            if (collected != null)
            {
                // The last collection gone and the first made, with focus where it was: the hints follow.
                string Hint() => CouchBarViewModel.Instance.Hints.Any(h => h.Label == "Collections") ? "shown" : "not shown";
                main.Library.ApplyCollections(collected, Array.Empty<string>(), new[] { "Multiplayer" });
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                report.AppendLine($"  Collections hint with no collections: {Hint()} (should be not shown)");
                main.Library.ApplyCollections(collected, new[] { "Multiplayer" }, Array.Empty<string>());
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                report.AppendLine($"  Collections hint with the first one made: {Hint()} (should be shown)");
            }
            window.LibraryPage.ToggleSearch();
            main.SearchText = "a";
            Settle(window);
            Esc("with a search (should clear it)");
            Esc("with the search bar open and empty (should close it)");
            Press(XInputReader.B);
            report.AppendLine($"  B on a game: full screen {main.IsFullScreenLibrary} (should be True)");
            report.AppendLine($"  Esc held: taken {window.EscapeFromFullScreen(held: true, fromController: false)} (should be False), full screen {main.IsFullScreenLibrary}");
            Esc("with nothing open (should leave)");
            main.IsFullScreenLibrary = true;
            Settle(window);
            window.LibraryPage.FocusGames();
            Settle(window);
            heard.Clear();
            Press(XInputReader.Back);
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            report.AppendLine($"  sound of View, off: {string.Join(",", heard)} (should be Back)");
            report.AppendLine($"View again: full screen {main.IsFullScreenLibrary}: {State()}");
            report.AppendLine($"  tab row width changes in the 3 s after (should be a few, then none; 300 is a loop): {Relayouts(1500)} then {Relayouts(1500)}");
            window.LibraryPage.TabRow.Visibility = Visibility.Visible;
            // The game highlighted comes along to each view of Desktop mode, however far down it is there.
            int games = strip.Strip.OfType<GameCardViewModel>().Count();
            foreach (string view in new[] { SettingsViewModel.ViewModeDetailsList, SettingsViewModel.ViewModePosterGrid, SettingsViewModel.ViewModeShowcase })
            {
                main.SettingsVM.LibraryViewMode = view;
                foreach (int from in new[] { 5, games - 4, 3 })
                {
                    main.IsFullScreenLibrary = true;
                    Settle(window);
                    if (strip.Strip.OfType<GameCardViewModel>().ElementAtOrDefault(from) is not { } far) break;
                    window.LibraryPage.FocusGames(far);
                    Settle(window);
                    main.IsFullScreenLibrary = false;
                    PumpDispatcher(TimeSpan.FromMilliseconds(400));
                    report.AppendLine($"  {(OnGame() == far.Name ? "ok  " : "WRONG")} back to {view}: on {OnGame()} (should be {far.Name})");
                    File.WriteAllText(outPath, report.ToString());
                }
            }
            // From the tray: the window stays unseen until the change is done, and is on screen after it.
            bool Unseen() => DwmGetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 14 /* DWMWA_CLOAKED */, out int cloaked, sizeof(int)) == 0 && (cloaked & 1) != 0;
            window.Hide();
            Settle(window);
            bool? meanwhile = null;
            OpenFullScreenLibrary();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => meanwhile = Unseen());
            PumpDispatcher(TimeSpan.FromMilliseconds(1500));
            report.AppendLine($"From the tray: full screen {main.IsFullScreenLibrary}, unseen while it changes {meanwhile}, on screen after {window.IsVisible && !Unseen()} (should be True, True, True)");
            main.IsFullScreenLibrary = false;
            PumpDispatcher(TimeSpan.FromMilliseconds(400));
            report.AppendLine($"  and back: full screen {main.IsFullScreenLibrary}, on screen {window.IsVisible && !Unseen()} (should be False, True)");
            string placementAfter = $"{settings.MainWindowLeft:F0},{settings.MainWindowTop:F0} {settings.MainWindowWidth:F0}x{settings.MainWindowHeight:F0} max {settings.MainWindowMaximized}";
            report.AppendLine($"saved placement kept: {placementBefore == placementAfter} ({placementBefore} -> {placementAfter})");
            File.WriteAllText(outPath, report.ToString());
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, report + Environment.NewLine + "FAILED: " + ex);
        }
        finally
        {
            main.IsFullScreenLibrary = false;
            settings.ControllerSounds = soundsBefore;
            if (collected != null) main.Library.ApplyCollections(collected, Array.Empty<string>(), new[] { "Multiplayer" });
            foreach (var (file, bytes) in settingsBefore)
            {
                try
                {
                    if (bytes != null) File.WriteAllBytes(file, bytes);
                    else File.Delete(file);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Could not put {file} back as it was: {ex.Message}");
                }
            }
        }
        ExitApplication();
    }

    /// <summary>Whether the Library's header (its title and Add Game) shows: the first DockPanel on the page.</summary>
    private static string HeaderShown(MainWindow window) =>
        FindVisualChildren<TextBlock>(window.LibraryPage).FirstOrDefault(t => t.Text == "Library") is { } title ? (title.IsVisible ? "shown" : "hidden") : "?";
}
#endif
