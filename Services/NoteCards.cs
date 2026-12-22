using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.Services;

public enum NoteLineKind { Text, Bullet, Gap }

/// <summary>A line of a card: words with their inline links (<see cref="NoteLinks"/>), a bullet, or a gap between paragraphs.</summary>
public sealed record NoteCardLine(NoteLineKind Kind, IReadOnlyList<NotePart> Parts);

/// <summary>
/// A section of a game's note, as Your Setup has on the Overview: a "## " heading and the lines under it. Text before
/// the first heading is a section with no title (null). Every section but the first has a line above it. A link
/// standing on a line of its own is not repeated as a line: it is one of the section's <see cref="Links"/>, drawn as a
/// button.
/// </summary>
public sealed record NoteCard(string? Title, IReadOnlyList<NoteCardLine> Lines, IReadOnlyList<NotePart> Links, bool HasLineAbove)
{
    public bool HasTitle => Title != null;
}

/// <summary>
/// A game's note (Game Details › Notes) in sections, in one Your Note card. The note stays plain text: a line starting
/// "## " starts a section with that title, and a line starting "- " (or "* ", "• ") is a bullet. Text before the first
/// heading is a section with no title, so a note without headings is its words in the card.
/// </summary>
public static class NoteCards
{

    public static IReadOnlyList<NoteCard> Parse(string? note, Func<string, string>? expand = null)
    {
        var cards = new List<NoteCard>();
        if (string.IsNullOrWhiteSpace(note)) return cards;
        string? title = null;
        var lines = new List<string>();
        bool started = false;
        foreach (string raw in note.Replace("\r\n", "\n").Split('\n'))
        {
            if (HeadingOf(raw) is { } heading)
            {
                if (started) Add(cards, title, lines, expand);
                title = heading;
                lines = new List<string>();
                started = true;
                continue;
            }
            lines.Add(raw);
            if (raw.Trim().Length > 0) started = true;
        }
        if (started) Add(cards, title, lines, expand);
        return cards;
    }

    /// <summary>"## Saves" → "Saves"; two or more #, then a space. Null for anything else: "# of players: 4" is words.</summary>
    public static string? HeadingOf(string line)
    {
        string t = line.TrimStart();
        int hashes = 0;
        while (hashes < t.Length && t[hashes] == '#') hashes++;
        if (hashes < 2 || hashes >= t.Length || t[hashes] != ' ') return null;
        string heading = t[(hashes + 1)..].Trim();
        return heading.Length == 0 ? null : heading;
    }

    /// <summary>"- mod" → "mod": the bullet's words, or null when the line is no bullet.</summary>
    public static string? BulletOf(string line)
    {
        string t = line.TrimStart();
        if (t.Length >= 2 && (t[0] is '-' or '*' or '•') && t[1] == ' ') return t[2..].Trim();
        return null;
    }

    /// <summary>
    /// The note's words without the marks that make cards and bullets, for a search snippet or a line in Smart Search:
    /// "## Saves" reads "Saves", "- mod" reads "• mod".
    /// </summary>
    public static string Plain(string? note)
    {
        if (string.IsNullOrEmpty(note)) return string.Empty;
        var lines = note.Replace("\r\n", "\n").Split('\n')
            .Select(l => HeadingOf(l) ?? (BulletOf(l) is { } b ? "• " + b : l));
        return string.Join("\n", lines);
    }

    private static void Add(List<NoteCard> cards, string? title, List<string> raw, Func<string, string>? expand)
    {
        var lines = new List<NoteCardLine>();
        var links = new List<NotePart>();
        foreach (string line in raw)
        {
            if (line.Trim().Length == 0)
            {
                // One gap between paragraphs, never at the top or bottom of a card.
                if (lines.Count > 0 && lines[^1].Kind != NoteLineKind.Gap) lines.Add(new NoteCardLine(NoteLineKind.Gap, []));
                continue;
            }
            string? bullet = BulletOf(line);
            string words = bullet ?? line.Trim();
            var parts = NoteLinks.Split(words, expand);
            // A link alone on its line is the card's button, not a line as well.
            var real = parts.Where(p => p.Kind != NotePartKind.Text || p.Text.Trim().Length > 0).ToList();
            if (real.Count == 1 && real[0].Kind != NotePartKind.Text)
            {
                if (!links.Any(l => l.Target == real[0].Target)) links.Add(real[0]);
                continue;
            }
            lines.Add(new NoteCardLine(bullet != null ? NoteLineKind.Bullet : NoteLineKind.Text, parts));
        }
        while (lines.Count > 0 && lines[^1].Kind == NoteLineKind.Gap) lines.RemoveAt(lines.Count - 1);
        if (title == null && lines.Count == 0 && links.Count == 0) return;
        cards.Add(new NoteCard(title, lines, links, HasLineAbove: cards.Count > 0));
    }

    /// <summary>A link button's words: the site for a web address ("codmunity.gg"), the last folder or file name for a path.</summary>
    public static string LinkLabel(NotePart link)
    {
        string target = link.Target ?? link.Text;
        if (link.Kind == NotePartKind.Web && Uri.TryCreate(target, UriKind.Absolute, out var uri))
            return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        string trimmed = target.TrimEnd('\\');
        int slash = trimmed.LastIndexOf('\\');
        return slash >= 0 && slash < trimmed.Length - 1 ? trimmed[(slash + 1)..] : trimmed;
    }
}
