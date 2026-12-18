using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace TrayTrigger.Services;

public enum HelpBlockKind
{
    Heading,    // "## Text" or "### Text"
    Paragraph,  // plain line(s)
    Bullet,     // "- Text" or "1. Text"
    Note,       // "> Text" - rendered as a highlighted callout
    Code        // the lines between two ``` lines, as they are
}

/// <param name="Indent">Bullet nesting: 0 for "- text", 1 for "  - text" (two or more leading spaces).</param>
/// <param name="Number">A numbered step's number as written ("1."), shown in place of the bullet; empty for a bullet.</param>
public sealed record HelpBlock(HelpBlockKind Kind, string Text, int Indent = 0, string Number = "");

public sealed class HelpTopic
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public IReadOnlyList<HelpBlock> Blocks { get; init; } = Array.Empty<HelpBlock>();
}

/// <summary>One entry in the About tab's help index.</summary>
public sealed record HelpTopicLink(string Id, string Title);

/// <summary>A section of the help index: its display label and the topics under it.</summary>
public sealed record HelpTopicGroup(string Section, string Label, IReadOnlyList<HelpTopicLink> Topics);

/// <summary>
/// Loads "Learn more" help topics from files embedded in the exe. Topics live in the repo under
/// Help/&lt;section&gt;/&lt;name&gt;.md and are addressed as "section/name" (e.g. "tweaks/hags").
/// The csproj embeds Help\**\*.md, so adding a topic is adding a file - no code change.
///
/// Format is a deliberately tiny Markdown subset so it stays readable in any editor:
///   # Title            first line - becomes the dialog title
///   ## Heading         section heading (### reads the same)
///   - bullet           bullet item
///   1. step            numbered item
///   > note             highlighted callout (warnings, "requires restart", etc.)
///   ``` ... ```        lines to type or copy, kept as they are
///   blank line         paragraph break; consecutive plain lines join into one paragraph
/// In the text, **bold** and `code` (HelpDialog.AddInlines). Nothing else: a link or a table would show its marks
/// (HelpContentServiceTests looks for them).
/// </summary>
public static partial class HelpContentService
{
    private const string ResourcePrefix = "TrayTrigger.Help.";
    private static readonly Dictionary<string, HelpTopic?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock _lock = new();

    /// <summary>All topic ids embedded in the assembly, e.g. "tweaks/hags".</summary>
    public static IReadOnlyList<string> ListTopicIds()
    {
        return typeof(HelpContentService).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(n => n.Substring(ResourcePrefix.Length, n.Length - ResourcePrefix.Length - 3))
            .Select(n =>
            {
                // "tweaks.hags" -> "tweaks/hags". Only the first dot separates section from name;
                // topic names must not contain dots.
                int dot = n.IndexOf('.');
                return dot < 0 ? n : n.Substring(0, dot) + "/" + n.Substring(dot + 1);
            })
            .Append(WhatsNewTopicId)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// What's new in each release, as a Help page: built from the embedded WhatsNew.md (one heading per release, one per
    /// feature), so Help and both searches find a feature by what its note says, and there is no second copy to keep.
    /// </summary>
    internal const string WhatsNewTopicId = "updates/whats-new";

    /// <summary>WhatsNew.md as a Help page: "## 2.2.0" is "## New in 2.2.0", each "- **Feature** - text" a "### Feature" and its text.</summary>
    internal static string WhatsNewAsHelp(string notes)
    {
        var sb = new System.Text.StringBuilder("# What's new in each release\n\nWhat each stable release added, newest first. The full list of changes is in the changelog on GitHub.\n");
        foreach (string raw in notes.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal)) sb.Append("\n## New in ").Append(line[3..].Trim()).Append('\n');
            else if (sb.ToString().Contains("\n## New in ", StringComparison.Ordinal) && FeatureLine().Match(line) is { Success: true } m)
                sb.Append("\n### ").Append(m.Groups[1].Value.Trim()).Append("\n\n").Append(m.Groups[2].Value.Trim()).Append('\n');
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"^- \*\*(.+?)\*\*\s+[-–—]\s+(.+)$")]
    private static partial Regex FeatureLine();

    /// <summary>Exposed for tests: whether Help has a page for <paramref name="topicId"/>.</summary>
    internal static bool HasTopic(string topicId) => GetTopic(topicId) != null;

    /// <summary>Display order and labels for the help index and the dialog breadcrumb.</summary>
    private static readonly (string Section, string Label)[] SectionOrder =
    {
        ("tweaks", "Performance Tweaks"),
        ("profiles", "Performance Profiles"),
        ("dlss", "NVIDIA DLSS"),
        ("scanner", "Game Scanner"),
        ("traymenu", "Tray Menu"),
        ("tools", "Tools"),
        ("scripts", "Game Scripts"),
        ("library", "Library"),
        ("general", "General"),
        ("updates", "Updates"),
        ("troubleshooting", "Troubleshooting"),
    };

    /// <summary>Friendly section label for a topic id, e.g. "tweaks/hags" -> "Performance Tweaks".</summary>
    public static string SectionLabel(string topicId)
    {
        int slash = topicId.IndexOf('/');
        string section = slash < 0 ? topicId : topicId.Substring(0, slash);
        foreach (var (s, label) in SectionOrder)
        {
            if (string.Equals(s, section, StringComparison.OrdinalIgnoreCase)) return label;
        }
        return section.Length == 0 ? "Help" : char.ToUpperInvariant(section[0]) + section.Substring(1);
    }

    /// <summary>
    /// Every embedded topic grouped by section, in display order, with "overview"-style topics
    /// first within each group and the rest alphabetical by title.
    /// </summary>
    public static IReadOnlyList<HelpTopicGroup> GetIndex()
    {
        var groups = new List<HelpTopicGroup>();
        var bySection = ListTopicIds()
            .Select(id => (Id: id, Topic: GetTopic(id)))
            .Where(t => t.Topic != null)
            .GroupBy(t => t.Id.Contains('/') ? t.Id.Substring(0, t.Id.IndexOf('/')) : t.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        IEnumerable<string> orderedSections = SectionOrder.Select(s => s.Section)
            .Concat(bySection.Keys.Where(k => !SectionOrder.Any(s => string.Equals(s.Section, k, StringComparison.OrdinalIgnoreCase)))
                                  .OrderBy(k => k, StringComparer.OrdinalIgnoreCase));

        foreach (string section in orderedSections)
        {
            if (!bySection.TryGetValue(section, out var items)) continue;

            var links = items
                .OrderBy(t => t.Id.EndsWith("/overview", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                // Quotes are not part of the word: "\"Ultimate Plan\" ..." sorts under U, not first.
                // tools/Export-Wiki.ps1 orders the wiki index the same way.
                .ThenBy(t => t.Topic!.Title.Replace("\"", ""), StringComparer.OrdinalIgnoreCase)
                .Select(t => new HelpTopicLink(t.Id, t.Topic!.Title))
                .ToList();

            groups.Add(new HelpTopicGroup(section, SectionLabel(section + "/"), links));
        }

        return groups;
    }

    /// <summary>Returns the parsed topic, or null if no such embedded file exists.</summary>
    public static HelpTopic? GetTopic(string topicId)
    {
        if (string.IsNullOrWhiteSpace(topicId)) return null;

        lock (_lock)
        {
            if (_cache.TryGetValue(topicId, out var cached)) return cached;

            HelpTopic? topic = null;
            try
            {
                if (string.Equals(topicId.Trim(), WhatsNewTopicId, StringComparison.OrdinalIgnoreCase))
                {
                    using var notes = typeof(HelpContentService).Assembly.GetManifestResourceStream("WhatsNew.md");
                    topic = notes == null ? null : Parse(WhatsNewTopicId, WhatsNewAsHelp(new StreamReader(notes).ReadToEnd()));
                    _cache[topicId] = topic;
                    return topic;
                }
                string resourceName = ResourcePrefix + topicId.Trim().Replace('/', '.').Replace('\\', '.') + ".md";
                using var stream = typeof(HelpContentService).Assembly.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    topic = Parse(topicId, reader.ReadToEnd());
                }
                else
                {
                    LoggingService.Warn("Help", $"No embedded help topic '{topicId}' (resource '{resourceName}').");
                }
            }
            catch (Exception ex)
            {
                LoggingService.Warn("Help", $"Failed to load help topic '{topicId}': {ex.Message}");
            }

            _cache[topicId] = topic;
            return topic;
        }
    }

    /// <summary>Parses the tiny Markdown subset described on the class. Public for tests.</summary>
    public static HelpTopic Parse(string topicId, string content)
    {
        string title = topicId;
        var blocks = new List<HelpBlock>();
        var paragraph = new List<string>();

        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new HelpBlock(HelpBlockKind.Paragraph, string.Join(" ", paragraph)));
            paragraph.Clear();
        }

        bool titleSeen = false;
        List<string>? code = null;
        foreach (string raw in content.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();

            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                if (code != null) blocks.Add(new HelpBlock(HelpBlockKind.Code, string.Join('\n', code)));
                code = code == null ? [] : null;
                continue;
            }
            if (code != null)
            {
                code.Add(line);
                continue;
            }

            if (line.Length == 0)
            {
                FlushParagraph();
                continue;
            }

            if (!titleSeen && line.StartsWith("# ", StringComparison.Ordinal))
            {
                title = line.Substring(2).Trim();
                titleSeen = true;
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushParagraph();
                // A ### heading is under the ## before it: Indent 1, so Ask can read it as part of that section.
                blocks.Add(new HelpBlock(HelpBlockKind.Heading, line.TrimStart('#').Trim(), Indent: line.StartsWith("### ", StringComparison.Ordinal) ? 1 : 0));
                continue;
            }

            if (NumberedLine().Match(line) is { Success: true } step)
            {
                FlushParagraph();
                blocks.Add(new HelpBlock(HelpBlockKind.Bullet, step.Groups[2].Value.Trim(), Number: step.Groups[1].Value));
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushParagraph();
                blocks.Add(new HelpBlock(HelpBlockKind.Bullet, line.Substring(2).Trim()));
                continue;
            }

            // "  - text" (indented two or more spaces) is a nested bullet under the previous one.
            string unindented = line.TrimStart(' ');
            if (line.Length - unindented.Length >= 2 && unindented.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushParagraph();
                blocks.Add(new HelpBlock(HelpBlockKind.Bullet, unindented.Substring(2).Trim(), Indent: 1));
                continue;
            }

            if (line.StartsWith("> ", StringComparison.Ordinal))
            {
                FlushParagraph();
                blocks.Add(new HelpBlock(HelpBlockKind.Note, line.Substring(2).Trim()));
                continue;
            }

            paragraph.Add(line.Trim());
        }

        FlushParagraph();

        return new HelpTopic { Id = topicId, Title = title, Blocks = blocks };
    }

    [GeneratedRegex(@"^(\d{1,2}\.) (.+)$")]
    private static partial Regex NumberedLine();
}
