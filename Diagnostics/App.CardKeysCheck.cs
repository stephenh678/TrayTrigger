#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// --test-card-keys &lt;out.txt&gt;: in each card view (Poster Grid, Extra Large, Compact Icons) puts keyboard focus on
/// the first card, sends arrow keys, Home, End and Page Down through WPF's input pipeline, and lists after each key
/// which element has focus: the card (by its game's place in the list and its row and column on screen) or something
/// else. Settings are put back as they were.
/// </summary>
public partial class App
{
    private void RunCardKeysCheck(string outPath)
    {
        _skipSettingsSaveOnExit = true;
        var report = new StringBuilder();
        string settingsFile = Path.Combine(_storageService.BaseDirectory, "settings.json");
        var settingsBefore = new[] { settingsFile, settingsFile + ".bak" }.ToDictionary(f => f, f => File.Exists(f) ? File.ReadAllBytes(f) : null);
        var window = _mainWindow!;
        var main = _mainViewModel!;
        string modeBefore = main.SettingsVM.LibraryViewMode;
        try
        {
            window.WindowState = WindowState.Normal;
            window.Show();
            window.Activate();
            window.Width = 1400;
            window.Height = 860;
            main.CurrentSection = NavSection.Library;
            var page = (LibraryView)window.FindName("LibraryPage");
            var games = main.FilteredGames.Cast<GameCardViewModel>().ToList();
            report.AppendLine($"{games.Count} games in the list");

            foreach (var mode in new[] { SettingsViewModel.ViewModePosterGrid, SettingsViewModel.ViewModeExtraLarge, SettingsViewModel.ViewModeCompactIcons })
            {
                main.SettingsVM.LibraryViewMode = mode;
                Settle(window);
                var cards = Descendants(page).OfType<Border>()
                    .Where(b => b.IsVisible && b.Focusable && b.DataContext is GameCardViewModel && b.Name == "CardBorder")
                    .ToList();
                report.AppendLine($"## {mode}: {cards.Count} cards realised");
                if (cards.Count == 0) continue;
                double firstTop = cards[0].TranslatePoint(new Point(), page).Y;
                int perRow = cards.Count(c => Math.Abs(c.TranslatePoint(new Point(), page).Y - firstTop) < 2);
                report.AppendLine($"  {perRow} cards per row");

                string Where()
                {
                    var f = Keyboard.FocusedElement as FrameworkElement;
                    if (f == null) return "nothing focused";
                    int index = f.DataContext is GameCardViewModel g ? games.IndexOf(g) : -1;
                    string at = index >= 0 ? $"game {index} (row {index / perRow}, col {index % perRow})" : "not a game";
                    string what = f is Border { Name: "CardBorder" } ? "card" : $"{f.GetType().Name} '{f.Name}' {(f as ContentControl)?.Content}";
                    return $"{what}, {at}";
                }

                Keyboard.Focus(cards[0]);
                Settle(window);
                report.AppendLine($"  start: {Where()}");
                foreach (var key in new[] { Key.Right, Key.Right, Key.Down, Key.Down, Key.Left, Key.Left, Key.Left, Key.Up, Key.End, Key.Home, Key.PageDown, Key.PageUp, Key.Tab, Key.Right })
                {
                    SendTestKey(key);
                    Settle(window);
                    report.AppendLine($"  {key,-9} -> {Where()}");
                }

                // A click between the cards (on the scroller, as on its scroll bar), then Right: the keys carry on in the
                // games instead of scrolling the page.
                var scroller = Descendants(page).OfType<ScrollViewer>().First(v => v.Name == "CardScroller");
                Keyboard.Focus(scroller);
                report.AppendLine($"  scroller focusable: {scroller.Focusable}");
                foreach (var routed in new[] { UIElement.PreviewMouseLeftButtonDownEvent, UIElement.MouseLeftButtonDownEvent })
                    scroller.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = routed });
                Settle(window);
                report.AppendLine($"  click     -> {Where()}");
                SendTestKey(Key.Right);
                Settle(window);
                report.AppendLine($"  Right     -> {Where()}");
            }
            CheckPageKeys(window, main, report);
            File.WriteAllText(outPath, report.ToString());
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, report + Environment.NewLine + "FAILED: " + ex);
        }
        finally
        {
            main.SettingsVM.LibraryViewMode = modeBefore;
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

    /// <summary>Ctrl+Tab along the tabs of every page with a strip of them, past its end and back, and Ctrl+F on Play Stats.</summary>
    private void CheckPageKeys(MainWindow window, MainViewModel main, StringBuilder report)
    {
        // Ctrl is set held for this thread only, so nothing is sent to Windows.
        void Chord(Key key, params int[] held)
        {
            var keys = new byte[256];
            GetKeyboardState(keys);
            foreach (int k in held) keys[k] = 0x80;
            SetKeyboardState(keys);
            InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            foreach (int k in held) keys[k] = 0;
            SetKeyboardState(keys);
            Settle(window);
        }
        const int ctrl = 0xA2, shift = 0xA0; // the left ones: WPF asks for left and right apart
        foreach (var section in new[] { NavSection.PlayStats, NavSection.Activity, NavSection.System, NavSection.Settings, NavSection.About })
        {
            main.CurrentSection = section;
            Settle(window);
            var strip = Descendants(window).OfType<StackPanel>().First(p => p.IsVisible && p.Name == "PageTabs");
            var tabs = strip.Children.OfType<Button>().ToList();
            string On() => tabs.FirstOrDefault(t => t.Tag is true)?.Content as string ?? "none";
            report.AppendLine($"## {section}: {tabs.Count} tabs, on {On()}");
            for (int n = 0; n < tabs.Count; n++) { Chord(Key.Tab, ctrl); report.AppendLine($"  Ctrl+Tab -> {On()}"); }
            for (int n = 0; n < tabs.Count; n++) { Chord(Key.Tab, ctrl, shift); report.AppendLine($"  Ctrl+Shift+Tab -> {On()}"); }
        }
        main.CurrentSection = NavSection.PlayStats;
        Settle(window);
        Chord(Key.F, ctrl);
        report.AppendLine($"Play Stats, Ctrl+F: filter open {window.PlayStatsPage.IsFilterFlyoutOpen}, focus {Keyboard.FocusedElement?.GetType().Name}");

        // With Smart Search over the page, the page's keys wait and Escape closes the panel from any of its buttons.
        main.CurrentSection = NavSection.Settings;
        Settle(window);
        window.AskPanel.Open();
        Settle(window);
        var settingsTabs = Descendants(window).OfType<StackPanel>().First(p => p.IsVisible && p.Name == "PageTabs").Children.OfType<Button>().ToList();
        string before = settingsTabs.First(t => t.Tag is true).Content as string ?? "";
        Chord(Key.Tab, ctrl);
        Chord(Key.F, ctrl);
        report.AppendLine($"Smart Search open, Ctrl+Tab and Ctrl+F: tab unchanged {settingsTabs.First(t => t.Tag is true).Content as string == before}, box has the cursor {window.AskPanel.TakesEscape}");
        window.AskPanel.ClearButton.Focus();
        Chord(Key.Escape);
        report.AppendLine($"Escape on its Clear button (focusable {window.AskPanel.ClearButton.IsVisible}): panel open {window.AskPanel.IsOpen}");

        // What's New's Send Feedback closes it and lands on About's Feedback tab.
        if (Views.WhatsNewDialog.CreateForCapture(afterUpdate: true) is { } whatsNew)
        {
            whatsNew.Show();
            Settle(whatsNew);
            Descendants(whatsNew).OfType<Button>().First(b => b.Content as string == "Send Feedback")
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Settle(window);
            report.AppendLine($"What's New, Send Feedback: window open {whatsNew.IsVisible}, on {main.CurrentSection} / {main.CurrentAboutSection}");
        }
    }
}
#endif
