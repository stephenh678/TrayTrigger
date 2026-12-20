using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TrayTrigger.Models;

namespace TrayTrigger.Views;

/// <summary>
/// The drawer Search everything and Smart Search open in, so both look and open the same: the sheet slides in from the
/// right over the dimmed window (in over 340 ms easing to a stop, out over 220 ms speeding up, as Game Details' side
/// panel), its left edge drags to resize, and the width is kept for both. Each panel keeps its own box, rows and keys.
/// </summary>
internal sealed class SearchDrawer
{
    private const double SlideMs = 340, SlideOutMs = 220, ShadowReach = 48;
    // 500 until dragged; never narrower than the box and its lines need, nor wider than 85% of the window, as Game Details.
    private const double DefaultSheetWidth = 500, MinSheetWidth = 420;

    private readonly UserControl _owner;
    private readonly Border _sheet;
    private readonly TranslateTransform _slide;
    private readonly UIElement _scrim;
    private readonly Func<AppSettings?> _settings;
    private readonly Func<Action?> _save;
    /// <summary>Sliding out: already closed as far as everything else is concerned, still drawn until the slide ends.</summary>
    private bool _closing;
    private int _slideRun;

    internal SearchDrawer(UserControl owner, Border sheet, TranslateTransform slide, UIElement scrim, string gripName,
        Func<AppSettings?> settings, Func<Action?> save)
    {
        _owner = owner;
        _sheet = sheet;
        _slide = slide;
        _scrim = scrim;
        _settings = settings;
        _save = save;
        AddResizeGrip(gripName);
    }

    internal bool IsOpen => _owner.Visibility == Visibility.Visible && !_closing;

    // Measured on the window, not the drawer: collapsed, it has no width of its own yet.
    private double MaxSheetWidth => Math.Max(MinSheetWidth, Math.Round(((_owner.Parent as FrameworkElement)?.ActualWidth ?? _owner.ActualWidth) * 0.85));

    /// <summary>The saved width, kept inside the window as it is now.</summary>
    private void ApplyWidth() => _sheet.Width = Math.Clamp(_settings()?.AskPanelWidth ?? DefaultSheetWidth, MinSheetWidth, MaxSheetWidth);

    /// <summary>
    /// The left edge drags to make the drawer wider or narrower, its right edge staying on the window's: Game Details'
    /// own grip (<see cref="SidePanelHost.NewResizeGrip"/>). The width is kept for next time, for both searches.
    /// </summary>
    private void AddResizeGrip(string name)
    {
        var content = _sheet.Child;
        _sheet.Child = null;
        var grip = SidePanelHost.NewResizeGrip(name);
        grip.DragDelta += (_, e) => _sheet.Width = Math.Clamp(Math.Round(_sheet.Width - e.HorizontalChange), MinSheetWidth, MaxSheetWidth);
        grip.DragCompleted += (_, _) =>
        {
            if (_settings() is not { } settings) return;
            settings.AskPanelWidth = _sheet.Width;
            _save()?.Invoke();
        };
        var host = new Grid();
        host.Children.Add(content);
        host.Children.Add(grip);
        _sheet.Child = host;
        _owner.SizeChanged += (_, _) => { if (IsOpen) ApplyWidth(); };
    }

    /// <summary>Far enough right that the sheet, shadow and all, is past the window's edge.</summary>
    private double Offstage => _sheet.Width + _sheet.Margin.Right + ShadowReach;

    /// <summary>Slides the drawer in, at the saved width. Opened again while sliding out, it turns back from where it is.</summary>
    internal void Open()
    {
        ApplyWidth();
        if (!_closing)
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _slide.X = Offstage;
            _scrim.BeginAnimation(UIElement.OpacityProperty, null);
            _scrim.Opacity = 0;
        }
        _closing = false;
        _owner.IsHitTestVisible = true;
        _owner.Visibility = Visibility.Visible;
        Slide(opening: true);
    }

    /// <summary>
    /// Closed at once for everything else (and clicks go through), drawn until it has slid out. The cursor is moved
    /// (<paramref name="moveFocus"/>) before the slide starts.
    /// </summary>
    internal void Close(Action moveFocus)
    {
        _closing = true;
        _owner.IsHitTestVisible = false;
        moveFocus();
        Slide(opening: false);
    }

    private void Slide(bool opening)
    {
        int run = ++_slideRun;
        double to = opening ? 0 : Offstage;
        if (!SystemParameters.ClientAreaAnimation)
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
            _scrim.BeginAnimation(UIElement.OpacityProperty, null);
            _slide.X = to;
            _scrim.Opacity = opening ? 1 : 0;
            if (!opening) _owner.Visibility = Visibility.Collapsed;
            _closing = false;
            return;
        }
        double from = _slide.X;
        double ms = opening ? SlideMs : Math.Max(1, SlideOutMs * (to - from) / Math.Max(1, Offstage));
        var glide = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = opening ? new QuinticEase { EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseIn },
        };
        glide.Completed += (_, _) =>
        {
            if (run != _slideRun || opening) return;
            _owner.Visibility = Visibility.Collapsed;
            _closing = false;
        };
        _slide.BeginAnimation(TranslateTransform.XProperty, glide);
        _scrim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(opening ? 1 : 0, TimeSpan.FromMilliseconds(opening ? SlideMs : SlideOutMs))
        {
            EasingFunction = new CubicEase { EasingMode = opening ? EasingMode.EaseOut : EasingMode.EaseIn },
        });
    }

    /// <summary>The row Enter would choose gets the hover wash.</summary>
    internal static void Paint<T>(List<(T, Button Row)> rows, int selected)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (i == selected) rows[i].Row.SetResourceReference(Control.BackgroundProperty, "BrushSurfaceHover");
            else rows[i].Row.Background = Brushes.Transparent;
        }
    }

    /// <summary>
    /// Above the results when a typo was fixed: "Showing results for hags", and a button that searches the words as typed.
    /// </summary>
    internal static DockPanel SpellingNote(string searched, string typed, Action asTyped)
    {
        var line = new DockPanel { Margin = new Thickness(10, 6, 4, 4), LastChildFill = true };
        var again = new Button { Content = $"Search for “{typed.Trim()}”", Margin = new Thickness(8, 0, 0, 0), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        again.SetResourceReference(FrameworkElement.StyleProperty, "ModernGhostButton");
        AutomationProperties.SetName(again, $"Search for {typed.Trim()} as typed");
        again.Click += (_, _) => asTyped();
        DockPanel.SetDock(again, Dock.Right);
        line.Children.Add(again);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        text.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
        text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        text.Inlines.Add(new System.Windows.Documents.Run("Showing results for "));
        text.Inlines.Add(new System.Windows.Documents.Run(searched.Trim()) { FontWeight = FontWeights.SemiBold });
        line.Children.Add(text);
        AutomationProperties.SetName(line, $"Showing results for {searched.Trim()}");
        return line;
    }

    /// <summary>The button under the recent list that empties it.</summary>
    internal static Button ClearRecentButton(Action clear)
    {
        var button = new Button { Content = "Clear Recent", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 4, 2), Focusable = false };
        button.SetResourceReference(FrameworkElement.StyleProperty, "ModernGhostButton");
        AutomationProperties.SetName(button, "Clear recent searches");
        button.Click += (_, _) => clear();
        return button;
    }

    /// <summary>
    /// The window itself holds the cursor. Its logical focus is set too, not just the keyboard's: a window
    /// that is deactivated (a dialog opens) and activated again goes back to its logical focus, and one
    /// with none comes back with the cursor nowhere.
    /// </summary>
    internal static void FocusWindow(DependencyObject inside)
    {
        if (Window.GetWindow(inside) is not { } window) return;
        FocusManager.SetFocusedElement(window, window);
        window.Focus();
    }

    /// <summary>
    /// The filter chips above the box: All, then one chip for each section heading in the results, named as the heading
    /// and in its order, with how many rows it has, outlined as Smart Search's game chip. So the chips always add up to
    /// All, and a chip shows exactly the rows under its heading. Shown only when there are two headings or more.
    /// They stay on one line: those that don't fit wait behind a last "+N" chip, which shows them all.
    /// Returns the chip still chosen: one with nothing left falls back to All.
    /// </summary>
    internal static string? FillChips(Panel host, IReadOnlyList<string> headingOfEach, string? selected, Action<string?> pick)
    {
        host.Children.Clear();
        var headings = new List<string>();
        foreach (string h in headingOfEach) if (!headings.Contains(h)) headings.Add(h);
        if (selected != null && !headings.Contains(selected)) selected = null;
        host.Visibility = headings.Count < 2 ? Visibility.Collapsed : Visibility.Visible;
        if (headings.Count < 2) return null;
        var state = ChipLines.GetValue(host, h =>
        {
            var line = new ChipLine();
            h.SizeChanged += (_, e) => { if (e.WidthChanged) Fit(h); };
            return line;
        });
        // Other results, other headings: back to one line.
        string key = string.Join("|", headings);
        if (key != state.Key) state.Expanded = false;
        state.Key = key;
        host.Children.Add(Chip("All", headingOfEach.Count, selected == null, () => pick(null)));
        foreach (string heading in headings)
        {
            int count = 0;
            foreach (string h in headingOfEach) if (h == heading) count++;
            host.Children.Add(Chip(heading, count, selected == heading, () => pick(heading)));
        }
        state.Selected = selected;
        var more = new Button { Visibility = Visibility.Collapsed };
        more.SetResourceReference(FrameworkElement.StyleProperty, "SearchChipButton");
        more.Click += (_, _) => { state.Expanded = true; Fit(host); };
        host.Children.Add(more);
        Fit(host);
        // Shown just now, the line has no width yet: fitted again once it has.
        host.Dispatcher.BeginInvoke(() => Fit(host), System.Windows.Threading.DispatcherPriority.Loaded);
        return selected;
    }

    private sealed class ChipLine { public string Key = string.Empty; public bool Expanded; public string? Selected; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Panel, ChipLine> ChipLines = new();

    /// <summary>
    /// As many chips as fit on one line, in order, All and the chosen one always among them; the rest behind "+N".
    /// Once "+N" is pressed, all of them, on as many lines as they need, until the results have other headings.
    /// </summary>
    private static void Fit(Panel host)
    {
        if (!ChipLines.TryGetValue(host, out var state) || host.Children.Count < 3 || host.Children[^1] is not Button more) return;
        var chips = new List<UIElement>();
        for (int i = 0; i < host.Children.Count - 1; i++) chips.Add(host.Children[i]);
        foreach (var c in chips) c.Visibility = Visibility.Visible;
        more.Visibility = Visibility.Collapsed;
        double room = host.ActualWidth;
        if (state.Expanded || room <= 0) return;
        double Width(UIElement e)
        {
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return e.DesiredSize.Width;
        }
        var widths = chips.Select(Width).ToList();
        if (widths.Sum() <= room) return;
        int chosen = state.Selected == null ? 0 : 1 + chips.Skip(1).Select(c => AutomationProperties.GetItemStatus(c)).ToList().IndexOf("selected");
        if (chosen < 0) chosen = 0;
        // Measured while shown: a hidden chip measures nothing.
        more.Content = "+" + (chips.Count - 1);
        more.Visibility = Visibility.Visible;
        double moreWidth = Width(more);
        more.Visibility = Visibility.Collapsed;
        double used = widths[0] + (chosen > 0 ? widths[chosen] : 0) + moreWidth;
        int hidden = 0;
        for (int i = 1; i < chips.Count; i++)
        {
            if (i == chosen) continue;
            if (hidden == 0 && used + widths[i] <= room) { used += widths[i]; continue; }
            chips[i].Visibility = Visibility.Collapsed;
            hidden++;
        }
        if (hidden == 0) return;
        more.Content = "+" + hidden;
        AutomationProperties.SetName(more, $"Show {hidden} more filters");
        more.Visibility = Visibility.Visible;
    }

    private static Button Chip(string name, int count, bool on, Action pick)
    {
        var words = new StackPanel { Orientation = Orientation.Horizontal };
        words.Children.Add(new TextBlock { Text = name });
        var number = new TextBlock { Text = count.ToString(), Margin = new Thickness(6, 0, 0, 0) };
        if (!on) number.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
        words.Children.Add(number);
        var chip = new Button { Content = words };
        chip.SetResourceReference(FrameworkElement.StyleProperty, "SearchChipButton");
        if (on)
        {
            chip.SetResourceReference(Control.ForegroundProperty, "BrushAccentText");
            chip.SetResourceReference(Control.BorderBrushProperty, "BrushAccent");
            chip.SetResourceReference(Control.BackgroundProperty, "BrushAccentWash");
            AutomationProperties.SetItemStatus(chip, "selected");
        }
        AutomationProperties.SetName(chip, $"Show {(name == "All" ? "all results" : name)}, {count}");
        chip.Click += (_, _) => pick();
        return chip;
    }

    /// <summary>The keys under the box, each as a key pill (Settings' shortcut list's look) with what it does beside it.</summary>
    internal static void FillKeys(Panel host, params (string Key, string Does)[] keys)
    {
        host.Children.Clear();
        foreach (var (key, does) in keys)
        {
            var label = new TextBlock { Text = key };
            label.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBadge");
            label.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            var pill = new Border { Child = label, VerticalAlignment = VerticalAlignment.Center };
            pill.SetResourceReference(FrameworkElement.StyleProperty, "KeyPill");
            var text = new TextBlock { Text = does, Margin = new Thickness(5, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBadge");
            text.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextMuted");
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            pair.Children.Add(pill);
            pair.Children.Add(text);
            host.Children.Add(pair);
        }
        AutomationProperties.SetName(host, string.Join(" · ", Array.ConvertAll(keys, k => $"{k.Key} {k.Does.ToLowerInvariant()}")));
    }
}
