using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TrayTrigger.Services;

/// <summary>What a piece of a note is: words, a web address, or a place on this PC.</summary>
public enum NotePartKind { Text, Web, Path }

/// <summary>A piece of a note: its words as written, and for a link what it opens (the address, or the path with %VARIABLES% filled in).</summary>
public sealed record NotePart(NotePartKind Kind, string Text, string? Target = null);

/// <summary>
/// The links in a game's note (Game Details › Notes). A web address (http or https only) opens in the browser. A path on
/// one of this PC's own drives, or one that starts with a %VARIABLE% such as %APPDATA%, opens Explorer: a folder is
/// opened, a file is shown selected in its folder. Nothing is ever run, and nothing on another computer is opened (no
/// \\server paths, no file:// links, no network drives). An unquoted path runs to the end of its line, since folder names
/// have spaces; quotes end it sooner.
/// </summary>
public static class NoteLinks
{
    // A quoted path; a web address; a path to the end of its line. Paths start with a drive (C:\) or a %VARIABLE%.
    private static readonly Regex Parts = new(
        "\"(?<quoted>(?:[A-Za-z]:\\\\|%[A-Za-z_][A-Za-z0-9_()]*%)[^\"\\r\\n]*)\""
        + "|(?<web>\\bhttps?://[^\\s<>\"]+)"
        + "|(?<path>(?:(?<![\\w\\\\/])[A-Za-z]:\\\\|(?<![\\w%])%[A-Za-z_][A-Za-z0-9_()]*%(?=\\\\|[\\s]|$))[^\\r\\n\"<>|*?]*)",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private const string TrailingPunctuation = ".,;:!?'";

    /// <summary>The note in pieces, in order; a path that doesn't land on one of this PC's drives stays as words.</summary>
    public static IReadOnlyList<NotePart> Split(string? note, Func<string, string>? expand = null)
    {
        var parts = new List<NotePart>();
        if (string.IsNullOrEmpty(note)) return parts;
        expand ??= Environment.ExpandEnvironmentVariables;
        int at = 0;
        foreach (Match m in Parts.Matches(note))
        {
            string text;
            NotePart? link;
            int start = m.Index, length = m.Length;
            if (m.Groups["quoted"].Success)
            {
                text = m.Value;
                link = PathPart(text, m.Groups["quoted"].Value, expand);
            }
            else
            {
                string raw = m.Value;
                string trimmed = TrimEnd(raw);
                text = trimmed;
                length = trimmed.Length;
                link = m.Groups["web"].Success ? WebPart(trimmed) : PathPart(trimmed, trimmed, expand);
            }
            if (link == null || length == 0) continue;
            if (start > at) parts.Add(new NotePart(NotePartKind.Text, note[at..start]));
            parts.Add(link);
            at = start + length;
        }
        if (at < note.Length) parts.Add(new NotePart(NotePartKind.Text, note[at..]));
        return parts;
    }

    /// <summary>The end of a sentence or a closing bracket left off a link: "see C:\Games\Mods." or "(https://example.com)".</summary>
    private static string TrimEnd(string raw)
    {
        string s = raw.TrimEnd();
        while (s.Length > 0)
        {
            char last = s[^1];
            if (TrailingPunctuation.IndexOf(last) >= 0) s = s[..^1].TrimEnd();
            else if (last == ')' && Count(s, '(') < Count(s, ')')) s = s[..^1].TrimEnd();
            else break;
        }
        return s;
    }

    private static int Count(string s, char c)
    {
        int n = 0;
        foreach (char ch in s) if (ch == c) n++;
        return n;
    }

    private static NotePart? WebPart(string url) =>
        IsWebAddress(url) ? new NotePart(NotePartKind.Web, url, url) : null;

    /// <summary>An absolute http or https address with a host: anything else (file:, javascript:, a bare word) is not opened.</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrEmpty(uri.Host);

    private static NotePart? PathPart(string text, string path, Func<string, string> expand)
    {
        string full = expand(path.Trim());
        return IsLocalPath(full) ? new NotePart(NotePartKind.Path, text, full) : null;
    }

    /// <summary>
    /// A full path on a drive letter: not \\server\share, \\?\, a device, file://, or a %VARIABLE% Windows doesn't
    /// have (it would stay as written). Whether the drive is a network one is asked only when it is opened.
    /// </summary>
    public static bool IsLocalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3) return false;
        if (!char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\') return false;
        if (path.Contains('%') || path.Contains("\\\\", StringComparison.Ordinal)) return false;
        return path.IndexOfAny(Path.GetInvalidPathChars()) < 0;
    }

    /// <summary>What a path link opens: a folder, or a file to show selected in its folder.</summary>
    public readonly record struct Place(string Path, bool IsFile);

    /// <summary>
    /// Where a path link goes. The path as written; else, as an unquoted path runs to the end of its line, the longest
    /// start of it (cut at a space) that is there; else the nearest folder above it that is there, but not the drive
    /// alone unless the note says just the drive. Null when none is, or the drive is a network one.
    /// </summary>
    public static Place? Resolve(string path, Func<string, bool>? folderExists = null, Func<string, bool>? fileExists = null,
        Func<string, bool>? isNetworkDrive = null)
    {
        folderExists ??= Directory.Exists;
        fileExists ??= File.Exists;
        isNetworkDrive ??= IsNetworkDrive;
        if (!IsLocalPath(path) || isNetworkDrive(path[..3])) return null;
        string root = path[..3];

        for (string candidate = path.TrimEnd(); candidate.Length >= 3;)
        {
            string trimmed = candidate.Length > 3 ? candidate.TrimEnd('\\', ' ') : candidate;
            if (folderExists(trimmed)) return new Place(trimmed, false);
            if (fileExists(trimmed)) return new Place(trimmed, true);
            int space = candidate.LastIndexOf(' ');
            if (space < 3) break;
            candidate = candidate[..space].TrimEnd();
        }
        string? parent = Path.GetDirectoryName(path.TrimEnd('\\', ' '));
        while (!string.IsNullOrEmpty(parent) && parent.Length > root.Length)
        {
            if (folderExists(parent)) return new Place(parent, false);
            parent = Path.GetDirectoryName(parent);
        }
        return null;
    }

    private static bool IsNetworkDrive(string root)
    {
        try { return new DriveInfo(root).DriveType is DriveType.Network or DriveType.NoRootDirectory; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // A drive Windows can't say anything about is treated as not this PC's own, so it isn't opened.
            return true;
        }
    }

    /// <summary>Opens a link from a note: the browser for a web address, Explorer for a path. Never starts a program.</summary>
    public static async Task OpenAsync(NotePart part)
    {
        if (part.Target is not { } target) return;
        if (part.Kind == NotePartKind.Web)
        {
            if (IsWebAddress(target)) ShellOpen.Open(target, "Notes", "the web page");
            return;
        }
        if (part.Kind != NotePartKind.Path) return;
        // Off the UI thread: a drive that has gone to sleep can take a while to answer.
        var place = await Task.Run(() => Resolve(target)).ConfigureAwait(true);
        if (place is not { } p)
        {
            LoggingService.Info("Notes", $"A path in a note isn't on this PC now: {target}");
            ShellOpen.ShowFailure?.Invoke("that folder: it isn't on this PC now");
            return;
        }
        if (p.IsFile) ShellOpen.Reveal(p.Path, "Notes", "the file's folder");
        else ShellOpen.OpenFolder(p.Path, "Notes", "the folder");
    }
}
