using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

/// <summary>
/// Help's words as the Help window draws them: headings, paragraphs, bullets (wrapped lines under the text, not the dot),
/// notes and code, with **bold** and `code` inside a line. Smart Search draws a Help answer with these too, so the same
/// words look the same in both. Sizes and colours are live resource references, so they follow the theme and the Text size
/// slider while they are on screen.
/// </summary>
internal static class HelpBlocks
{
    /// <summary>One block of a Help page. <paramref name="first"/>: the first on the page (a heading there has no space above it).</summary>
    public static UIElement Make(HelpBlock block, bool first = false) => block.Kind switch
    {
        HelpBlockKind.Heading => Heading(block.Text, first),
        HelpBlockKind.Bullet => Bullet(block.Text, block.Indent, block.Number),
        HelpBlockKind.Note => Note(block.Text),
        HelpBlockKind.Code => Code(block.Text),
        _ => Paragraph(block.Text),
    };

    /// <summary>The block at the body text size, as a live resource.</summary>
    private static TextBlock Body(TextBlock block, string brush)
    {
        block.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    public static TextBlock Heading(string text, bool first) => Body(new TextBlock
    {
        Text = AskPlain(text),
        Tag = "heading",
        FontWeight = FontWeights.SemiBold,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, first ? 0 : 14, 0, 6),
    }, "BrushAccentText");

    public static TextBlock Paragraph(string text)
    {
        var tb = Body(new TextBlock { LineHeight = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }, "BrushTextSecondary");
        AddInlines(tb, text);
        return tb;
    }

    /// <param name="number">A step's number ("1."), in place of the dot.</param>
    public static UIElement Bullet(string text, int indent = 0, string number = "")
    {
        var grid = new Grid { Margin = new Thickness(6 + indent * 18, 0, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var dot = Body(new TextBlock
        {
            Text = number.Length > 0 ? number : indent == 0 ? "•" : "◦",
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
        }, "BrushAccentText");
        var body = Body(new TextBlock { LineHeight = 18, TextWrapping = TextWrapping.Wrap }, "BrushTextSecondary");
        AddInlines(body, text);
        Grid.SetColumn(body, 1);
        grid.Children.Add(dot);
        grid.Children.Add(body);
        return grid;
    }

    public static UIElement Note(string text)
    {
        // The same note the settings pages use (the tip kind), on the card colour.
        var note = new NoteBar { Kind = NoteKind.Tip, Margin = new Thickness(0, 2, 0, 10) };
        note.SetResourceReference(Control.BackgroundProperty, "BrushDialogCard");
        AddInlines(note.MessageBlock, text);
        return note;
    }

    /// <summary>Lines of a file, each on its own line as written.</summary>
    public static TextBlock Code(string text)
    {
        var tb = Body(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 0, 10) }, "BrushTextSecondary");
        tb.Inlines.Add(CodeRun(text));
        return tb;
    }

    private static Run CodeRun(string text)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, "BrushTextPrimary");
        run.SetResourceReference(TextElement.FontFamilyProperty, "MonoFont");
        return run;
    }

    private static string AskPlain(string text) => text.Replace("**", string.Empty).Replace("`", string.Empty).Trim();

    /// <summary>
    /// The inline Markdown the topics use - **bold** and `code` - as Runs, so the markers never show literally (they did,
    /// in profiles/hdr.md). Unbalanced markers are left as plain text.
    /// </summary>
    public static void AddInlines(TextBlock target, string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            int bold = text.IndexOf("**", i, StringComparison.Ordinal);
            int code = text.IndexOf('`', i);
            int next = bold < 0 ? code : code < 0 ? bold : Math.Min(bold, code);
            if (next < 0)
            {
                target.Inlines.Add(new Run(text.Substring(i)));
                return;
            }
            if (next > i) target.Inlines.Add(new Run(text.Substring(i, next - i)));
            bool isBold = next == bold;
            int markerLen = isBold ? 2 : 1;
            int end = isBold ? text.IndexOf("**", next + 2, StringComparison.Ordinal) : text.IndexOf('`', next + 1);
            if (end < 0)
            {
                target.Inlines.Add(new Run(text.Substring(next)));
                return;
            }
            string inner = text.Substring(next + markerLen, end - next - markerLen);
            if (isBold)
            {
                var run = new Run(inner) { FontWeight = FontWeights.SemiBold };
                run.SetResourceReference(TextElement.ForegroundProperty, "BrushTextPrimary");
                target.Inlines.Add(run);
            }
            else target.Inlines.Add(CodeRun(inner));
            i = end + markerLen;
        }
    }
}
