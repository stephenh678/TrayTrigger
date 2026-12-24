using System;
using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The Activity &amp; History lines for what the player does to their tools: adding them, removing them, and every
/// change to one (Edit Tool, Rename, Change Category, Change Icon, Run as Administrator, Locate, and the same done to
/// several at once). A game that starts behaving differently then has the tool change on record beside it, as
/// <see cref="LibraryChanges"/> does for games. Launches aren't recorded: a tool started or closed with a game is in
/// that game's Played entry, and one opened by hand isn't history. Favorites aren't either, as for games.
/// Plain values in, text out.
/// </summary>
internal static class ToolChanges
{
    /// <summary>What a tool change can touch, as it reads in the detail.</summary>
    internal sealed record ToolSettings(
        string Name, string Category, string Launch, string WorkingDirectory, string Arguments, bool RunAsAdmin, bool HideWindow,
        string WithGames, string WaitBeforeGame, bool CloseAfterGames, bool ReopenAfterGames, string WhichGames, string Hotkey);

    /// <summary>
    /// The text values are trimmed, as Edit Tool's Save trims them: a tool added from a shortcut can keep the spaces
    /// its .lnk had, and a save that only trims them isn't a change. Which games is empty while the tool does nothing
    /// with games, where it has no meaning.
    /// </summary>
    public static ToolSettings Capture(ToolEntry t) => new(
        (t.Name ?? string.Empty).Trim(), string.Join(", ", ToolCatalog.CategoriesOf(t)), ToolCatalog.LaunchDisplay(t).Trim(),
        (t.WorkingDirectory ?? string.Empty).Trim(), (t.Arguments ?? string.Empty).Trim(),
        t.RunAsAdmin && !ToolCatalog.IsStoreApp(t), t.HideWindow && ToolCatalog.IsScript(t),
        ToolCatalog.StartsWithGames(t) ? StartIt : ToolCatalog.ClosesForGames(t) ? CloseIt : DoNothing,
        ToolCatalog.StartsWithGames(t) && t.WaitBeforeGame ? $"{t.WaitBeforeGameSeconds}s" : "off",
        ToolCatalog.StartsWithGames(t) && t.CloseAfterGames,
        ToolCatalog.ClosesForGames(t) && t.ReopenAfterGames,
        !ToolCatalog.IsWithGames(t) ? string.Empty
            : t.OnlyForCollections is { Count: > 0 } only ? "only games in " + string.Join(", ", only) : "every game",
        HotkeyManager.Normalize(t.Hotkey) ?? string.Empty);

    private const string StartIt = "start it", CloseIt = "close it", DoNothing = "do nothing";

    /// <summary>The changed settings' labels and "Label: old -> new" lines, in Edit Tool's order.</summary>
    private static (List<string> Labels, List<string> Lines) Diff(ToolSettings before, ToolSettings after)
    {
        var labels = new List<string>();
        var lines = new List<string>();
        void Text(string label, string was, string now)
        {
            if (string.Equals(was, now, StringComparison.Ordinal)) return;
            labels.Add(label);
            lines.Add($"{Capital(label)}: {Shown(was)} -> {Shown(now)}");
        }
        void Flag(string label, bool was, bool now)
        {
            if (was == now) return;
            labels.Add(label);
            lines.Add($"{Capital(label)}: {(was ? "on" : "off")} -> {(now ? "on" : "off")}");
        }

        Text("name", before.Name, after.Name);
        Text("category", before.Category, after.Category);
        Text("program", before.Launch, after.Launch);
        Text("working directory", before.WorkingDirectory, after.WorkingDirectory);
        Text("launch arguments", before.Arguments, after.Arguments);
        Flag("run as administrator", before.RunAsAdmin, after.RunAsAdmin);
        Flag("hide window", before.HideWindow, after.HideWindow);
        Text("when I launch a game", before.WithGames, after.WithGames);
        Text("wait before starting the game", before.WaitBeforeGame, after.WaitBeforeGame);
        Flag("close it when the game exits", before.CloseAfterGames, after.CloseAfterGames);
        Flag("open it again when the game exits", before.ReopenAfterGames, after.ReopenAfterGames);
        Text("which games", before.WhichGames, after.WhichGames);
        Text("hotkey", before.Hotkey, after.Hotkey);
        return (labels, lines);
    }

    /// <summary>
    /// "Discord (tool): run as administrator and hotkey changed", with each old and new value as the detail; null when
    /// nothing that's recorded changed (a favorite, say).
    /// </summary>
    public static (string Text, string Detail)? DescribeEdit(ToolSettings before, ToolSettings after, bool iconChanged = false)
    {
        var (labels, lines) = Diff(before, after);
        if (iconChanged)
        {
            labels.Add("icon");
            // A chosen picture, or a new program's own: Edit Tool takes a new program's icon when none was chosen.
            lines.Add("Icon: changed");
        }
        if (labels.Count == 0) return null;
        // Named by its new name: that is what the Tools page shows from now on.
        return ($"{after.Name} (tool): {EnglishText.JoinList(labels)} changed", string.Join("\n", lines));
    }

    /// <summary>
    /// The same change to several tools at once (Change Category, Run as Administrator): one entry, "3 tools: category
    /// changed", with each tool's old and new value in the detail. One tool reads as <see cref="DescribeEdit"/>.
    /// Null when none of them changed.
    /// </summary>
    public static (string Text, string Detail)? DescribeBatchEdit(IReadOnlyList<(ToolSettings Before, ToolSettings After)> edits)
    {
        var changed = edits.Select(e => (e.After.Name, Edit: e, Diff: Diff(e.Before, e.After))).Where(e => e.Diff.Labels.Count > 0).ToList();
        if (changed.Count == 0) return null;
        if (changed.Count == 1) return DescribeEdit(changed[0].Edit.Before, changed[0].Edit.After);
        var labels = changed.SelectMany(c => c.Diff.Labels).Distinct().ToList();
        string detail = string.Join("\n", changed.SelectMany(c => c.Diff.Lines.Select(line => $"{c.Name} - {line}")));
        return ($"{changed.Count} tools: {EnglishText.JoinList(labels)} changed", detail);
    }

    /// <summary>
    /// A collection ended (deleted, or its last game taken out of it), and the tools limited to it changed with it:
    /// "Collection Voice ended, so Discord no longer starts or closes with games" when a tool limited only to it went
    /// back to doing nothing, with each tool's old and new values as the detail. Null when no tool changed.
    /// </summary>
    public static (string Text, string Detail)? DescribeCollectionGone(string collection, IReadOnlyList<(ToolSettings Before, ToolSettings After)> edits)
    {
        if (DescribeBatchEdit(edits) is not { } batch) return null;
        var off = edits.Where(e => e.Before.WithGames != DoNothing && e.After.WithGames == DoNothing).Select(e => e.After.Name).ToList();
        string text = off.Count > 0
            ? $"Collection {collection} ended, so {EnglishText.JoinList(off)} no longer {(off.Count == 1 ? "starts or closes" : "start or close")} with games"
            : $"Collection {collection} ended, so the tools limited to it no longer list it";
        return (text, batch.Detail);
    }

    /// <summary>"Added Discord to Tools", "Added Discord and OBS Studio to Tools"; past three names, a count. Every name and its kind in the detail.</summary>
    public static (string Text, string Detail) DescribeAdded(IReadOnlyList<ToolEntry> added)
    {
        var names = added.Select(t => t.Name).ToList();
        string who = names.Count switch
        {
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            3 => $"{names[0]}, {names[1]} and {names[2]}",
            _ => $"{names.Count} tools",
        };
        string detail = string.Join("\n", added.Select(t => $"{t.Name} - {ToolCatalog.TypeLabel(t)}: {ToolCatalog.LaunchDisplay(t)}"));
        return ($"Added {who} to Tools", detail);
    }

    /// <summary>"Discord was removed from Tools" or "3 tools were removed from Tools".</summary>
    public static (string Text, string Detail) DescribeRemoved(IReadOnlyList<string> names)
    {
        bool one = names.Count == 1;
        string text = one ? $"{names[0]} was removed from Tools" : $"{names.Count} tools were removed from Tools";
        string detail = (one ? "" : string.Join(", ", names) + ". ")
            + (one ? "Only its shortcut in TrayTrigger was removed; the program itself wasn't touched."
                   : "Only their shortcuts in TrayTrigger were removed; the programs themselves weren't touched.")
            + " The removal could be undone for a few seconds.";
        return (text, detail);
    }

    /// <summary>"Discord was put back in Tools" or "3 tools were put back in Tools".</summary>
    public static string DescribeRestored(IReadOnlyList<string> names)
        => names.Count == 1 ? $"{names[0]} was put back in Tools" : $"{names.Count} tools were put back in Tools";

    private static string Shown(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string Capital(string label) => char.ToUpperInvariant(label[0]) + label[1..];
}
