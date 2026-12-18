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
}
