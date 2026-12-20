using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

/// <summary>
/// A game's note as text, with its web addresses and paths as links (<see cref="NoteLinks"/>): the one exception to
/// "a link opens only Help or a web page" (docs/ui-card-standard.md), since a path in your own note is where you said to
/// go. A link takes focus, so Tab and the controller reach it, and Enter opens it.
/// </summary>
public sealed class NoteText : TextBlock
{
    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(
        nameof(Parts), typeof(IReadOnlyList<NotePart>), typeof(NoteText), new PropertyMetadata(null, (d, _) => ((NoteText)d).Build()));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(NoteText), new PropertyMetadata(null, (d, _) => ((NoteText)d).Build()));

    public IReadOnlyList<NotePart>? Parts
    {
        get => (IReadOnlyList<NotePart>?)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    /// <summary>Run with the <see cref="NotePart"/> of the link clicked.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    public NoteText()
    {
        TextWrapping = TextWrapping.Wrap;
        SetResourceReference(FontSizeProperty, "FontSizeBody");
        SetResourceReference(ForegroundProperty, "BrushTextPrimary");
        LineHeight = double.NaN;
    }

    private void Build()
    {
        Inlines.Clear();
        if (Parts is not { } parts) return;
        foreach (var part in parts)
        {
            if (part.Kind == NotePartKind.Text)
            {
                Inlines.Add(new Run(part.Text));
                continue;
            }
            // On Click rather than Command: Smart Search presses a focused link by raising Click (Enter in its thread).
            var link = new Hyperlink(new Run(part.Text))
            {
                ToolTip = part.Kind == NotePartKind.Web ? "Opens in your browser" : "Opens in Explorer (nothing is run)",
            };
            link.SetResourceReference(Hyperlink.StyleProperty, "NoteLink");
            var command = OpenCommand;
            link.Click += (_, _) => { if (command?.CanExecute(part) == true) command.Execute(part); };
            System.Windows.Automation.AutomationProperties.SetName(link,
                part.Kind == NotePartKind.Web ? $"Web link {part.Text}" : $"Folder link {part.Text}");
            Inlines.Add(link);
        }
    }
}
