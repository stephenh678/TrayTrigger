using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayTrigger.Views;

/// <summary>
/// The search box in the Library, Tools and Activity search bars and the filter flyout: a ModernTextBox with the hotkey box's clear x inside its right edge. <see cref="Text"/> is the search, bound two-way by default; typing reaches
/// it 150 ms after the last keystroke, so a word typed quickly runs one search, while clearing it -
/// the x, Escape, or the host setting it - is immediate.
/// </summary>
public partial class SearchBox : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(SearchBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
        nameof(Placeholder), typeof(string), typeof(SearchBox), new PropertyMetadata("Search..."));

    public static readonly DependencyProperty ClearTextProperty = DependencyProperty.Register(
        nameof(ClearText), typeof(string), typeof(SearchBox), new PropertyMetadata("Clear search"));

    /// <summary>What the clear x is called (tooltip and screen reader): "Clear filter" on a filter box.</summary>
    public string ClearText
    {
        get => (string)GetValue(ClearTextProperty);
        set => SetValue(ClearTextProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    public SearchBox()
    {
        InitializeComponent();
        Box.SetBinding(TextBox.TextProperty, new Binding(nameof(Text))
        {
            Source = this,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
            Delay = 150,
        });
        // ModernTextBox shows its Tag as the hint.
        Box.SetBinding(TagProperty, new Binding(nameof(Placeholder)) { Source = this });
        Box.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Placeholder)) { Source = this });
    }

    /// <summary>True while the cursor is in the box.</summary>
    public bool IsBoxFocused => Box.IsKeyboardFocused;

    /// <summary>Puts the cursor in the box with its text selected (Ctrl+F).</summary>
    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }

    /// <summary>Types at the cursor, in place of what is selected, for Fullscreen mode's keyboard (<see cref="CouchKeyboard"/>).</summary>
    internal void TypeText(string text)
    {
        Box.SelectedText = text;
        Box.CaretIndex = Box.SelectionStart + Box.SelectionLength;
    }

    /// <summary>Takes away what is selected, or the character before the cursor; false when there is neither.</summary>
    internal bool Backspace()
    {
        if (Box.SelectionLength == 0)
        {
            if (Box.CaretIndex == 0) return false;
            Box.Select(Box.CaretIndex - 1, 1);
        }
        TypeText(string.Empty);
        return true;
    }

    /// <summary>Searches for what is in the box now, without waiting for the typing to stop; nothing when it already has.</summary>
    internal void SearchNow()
    {
        if (Box.Text != Text) Box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    /// <summary>The search box the cursor is in, on whichever page, or null.</summary>
    internal static SearchBox? WithCursor
    {
        get
        {
            DependencyObject? d = Keyboard.FocusedElement as Visual;
            while (d is not (null or SearchBox)) d = VisualTreeHelper.GetParent(d);
            return d as SearchBox;
        }
    }

    /// <summary>Ends the search, with what was typed just before. SetCurrentValue keeps the host's binding and passes the change on.</summary>
    public void Clear()
    {
        SearchNow();
        SetCurrentValue(TextProperty, string.Empty);
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        Clear();
        Box.Focus();
    }
}
