using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

/// <summary>
/// Fullscreen mode's keyboard, shown only when a controller is typing: the Library's search, and a game's note in Game
/// Details. It types into the box, which keeps the cursor: <see cref="GamepadNavigator"/> moves the picked key and
/// presses it, and a click or a tap presses one too. It never takes focus.
/// </summary>
public partial class CouchKeyboard : UserControl
{
    private const double KeyWidth = 52, KeyHeight = 44, Gap = 4;

    private readonly CouchKeyPad _pad = new();
    private readonly Dictionary<CouchKey, Button> _buttons = [];

    /// <summary>The box it types in, while it is open.</summary>
    private TextBox? _box;

    /// <summary>The keyboard open now, on any page or window; null when none is. Fullscreen mode's hints follow it.</summary>
    public static CouchKeyboard? Showing { get; private set; }

    /// <summary>A keyboard opened or closed, on any page or window.</summary>
    public static event Action? ShowingChanged;

    public CouchKeyboard()
    {
        InitializeComponent();
        for (int i = 0; i < CouchKeyPad.Columns; i++) Keys.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(KeyWidth) });
        for (int row = 0; row < CouchKeyPad.Rows.Count; row++)
        {
            Keys.RowDefinitions.Add(new RowDefinition { Height = new GridLength(KeyHeight) });
            int column = 0;
            foreach (var key in CouchKeyPad.Rows[row])
            {
                var button = new Button { Content = key.Label, Focusable = false, Margin = new Thickness(Gap / 2), Padding = new Thickness(0) };
                button.SetResourceReference(StyleProperty, "SegmentedTabButton");
                button.SetResourceReference(FontSizeProperty, key.Span == 1 ? "FontSizeHeading" : "FontSizeBody");
                button.Click += (_, _) =>
                {
                    _pad.MoveTo(key);
                    ShowCurrent();
                    PressCurrent();
                };
                Grid.SetRow(button, row);
                Grid.SetColumn(button, column);
                Grid.SetColumnSpan(button, key.Span);
                Keys.Children.Add(button);
                _buttons[key] = button;
                column += key.Span;
            }
        }
    }

    public bool IsOpen => _box != null;

    /// <summary>Opened or closed: the hints along the bottom follow.</summary>
    public event Action? OpenChanged;

    public void Open(SearchBox box) => Open(box.Box);

    public void Open(TextBox box)
    {
        if (IsOpen) return;
        _box = box;
        _pad.Reset();
        ShowCurrent();
        Visibility = Visibility.Visible;
        Showing = this;
        OpenChanged?.Invoke();
        ShowingChanged?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        _box = null;
        Visibility = Visibility.Collapsed;
        if (ReferenceEquals(Showing, this)) Showing = null;
        OpenChanged?.Invoke();
        ShowingChanged?.Invoke();
    }

    /// <summary>On to the next key that way; false when there is none.</summary>
    public bool Move(PadAction direction)
    {
        if (!_pad.Move(direction)) return false;
        ShowCurrent();
        return true;
    }

    /// <summary>Presses the picked key; false when it did nothing (Backspace with nothing to take away).</summary>
    public bool PressCurrent() => _pad.Current.Text is { } text ? Type(text) : Backspace();

    public bool Type(string text)
    {
        if (_box != null) TypeInto(_box, text);
        return true;
    }

    public bool Backspace() => _box != null && BackspaceIn(_box);

    /// <summary>Types at the cursor, in place of what is selected.</summary>
    internal static void TypeInto(TextBox box, string text)
    {
        box.SelectedText = text;
        box.CaretIndex = box.SelectionStart + box.SelectionLength;
    }

    /// <summary>Takes away what is selected, or the character before the cursor; false when there is neither.</summary>
    internal static bool BackspaceIn(TextBox box)
    {
        if (box.SelectionLength == 0)
        {
            if (box.CaretIndex == 0) return false;
            box.Select(box.CaretIndex - 1, 1);
        }
        TypeInto(box, string.Empty);
        return true;
    }

    private void ShowCurrent()
    {
        foreach (var (key, button) in _buttons) button.Tag = ReferenceEquals(key, _pad.Current);
    }
}
