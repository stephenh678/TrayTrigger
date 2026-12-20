using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

/// <summary>
/// The inside of a note card (Game Details › Notes): its lines, bullets with a dot, a little room between paragraphs,
/// links inside a line working (<see cref="NoteText"/>), and the links standing on lines of their own as buttons under
/// them: the site's name for a web address, the folder or file name for a path. A path only ever opens Explorer.
/// </summary>
public sealed class NoteCardContent : StackPanel
{
    public static readonly DependencyProperty CardProperty = DependencyProperty.Register(
        nameof(Card), typeof(NoteCard), typeof(NoteCardContent), new PropertyMetadata(null, (d, _) => ((NoteCardContent)d).Build()));

    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(NoteCardContent), new PropertyMetadata(null, (d, _) => ((NoteCardContent)d).Build()));

    public NoteCard? Card
    {
        get => (NoteCard?)GetValue(CardProperty);
        set => SetValue(CardProperty, value);
    }

    /// <summary>Run with the <see cref="NotePart"/> of the link pressed.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    private void Build()
    {
        Children.Clear();
        if (Card is not { } card) return;
        foreach (var line in card.Lines)
        {
            switch (line.Kind)
            {
                case NoteLineKind.Gap:
                    Children.Add(new Border { Height = 6 });
                    break;
                case NoteLineKind.Bullet:
                    var row = new DockPanel { Margin = new Thickness(2, 1, 0, 1) };
                    var dot = new TextBlock { Text = "•", Margin = new Thickness(0, 0, 8, 0) };
                    dot.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                    dot.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
                    DockPanel.SetDock(dot, Dock.Left);
                    row.Children.Add(dot);
                    row.Children.Add(new NoteText { Parts = line.Parts, OpenCommand = OpenCommand });
                    Children.Add(row);
                    break;
                default:
                    Children.Add(new NoteText { Parts = line.Parts, OpenCommand = OpenCommand, Margin = new Thickness(0, 1, 0, 1) });
                    break;
            }
        }
        if (card.Links.Count == 0) return;
        var buttons = new WrapPanel { Margin = new Thickness(0, card.Lines.Count > 0 ? 8 : 0, 0, 0) };
        foreach (var link in card.Links)
        {
            bool web = link.Kind == NotePartKind.Web;
            var glyph = new TextBlock { Text = web ? Glyphs.Globe : Glyphs.OpenFolderHorizontal, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            var label = new TextBlock { Text = NoteCards.LinkLabel(link), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 240 };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(glyph);
            content.Children.Add(label);
            var button = new Button
            {
                Content = content,
                Margin = new Thickness(0, 4, 8, 0),
                ToolTip = (web ? "Opens in your browser: " : "Opens in Explorer (nothing is run): ") + (link.Target ?? link.Text),
                Command = OpenCommand,
                CommandParameter = link,
            };
            button.SetResourceReference(StyleProperty, "ModernOutlineButton");
            System.Windows.Automation.AutomationProperties.SetName(button,
                web ? $"Open {NoteCards.LinkLabel(link)} in your browser" : $"Show {NoteCards.LinkLabel(link)} in Explorer");
            buttons.Children.Add(button);
        }
        Children.Add(buttons);
    }
}
