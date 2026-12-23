using System.IO;
using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Keeps the words on buttons, menus and dialogs the same everywhere.
/// <list type="bullet">
/// <item>Putting back what TrayTrigger changed is <b>Put Back</b> (Put Back, Put Back Preset, Put Back Settings Now).
/// Restore is for backups, and Reset is for Settings' defaults.</item>
/// <item>Commands are Title Case: buttons, menu items, a dialog's buttons and its title. Links (HelpLinkButton)
/// and descriptions are sentence case.</item>
/// <item>A label's ellipsis is three dots ("Browse..."). The single "…" character is only for text cut short.</item>
/// </list>
/// </summary>
public class WordingGuardTests
{
    // Words that stay lower case inside a Title Case label.
    private static readonly HashSet<string> SmallWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "and", "or", "to", "in", "on", "of", "for", "by", "with", "from", "at", "as", "per", "vs", "&amp;", "&",
    };

    // Menu items that are a status line or a link to Help, not a command.
    private static readonly HashSet<string> NotCommands = new(StringComparer.Ordinal)
    {
        "RAWG needs a key in Settings",
        "Where game info comes from",
    };

    // Names their owners write in lower case, which stay that way in a Title Case label.
    private static readonly HashSet<string> LowerCaseNames = new(StringComparer.Ordinal) { "itch.io" };

    [Fact]
    public void OldNamesForPuttingBack_AreGone()
    {
        var retired = new Regex(@"Restore Previous|Restored previous|Undo Preset|Restore Settings Now|""Restore Defaults""|Open Containing Folder|Restore All");
        var files = Sources("*.cs").Concat(Sources("*.xaml")).Concat(Sources("*.md").Where(f => f.StartsWith("Help/")));
        var offenders = Offenders(files, retired);

        Assert.True(offenders.Count == 0,
            "Putting back what TrayTrigger changed is \"Put Back\"; Restore is for backups. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// Help names the button the app shows. A tweak row's button is Put Back, so Help never says "Revert".
    /// </summary>
    [Fact]
    public void Help_SaysPutBack_NotRevert()
    {
        var offenders = Offenders(Sources("*.md").Where(f => f.StartsWith("Help/")), new Regex(@"\bRevert\b"));
        Assert.True(offenders.Count == 0, "The tweak button is Put Back; write Put Back in Help. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// One name for one thing: leaving the app is Exit TrayTrigger (the sidebar and the tray menu), and the launcher's
    /// own page for a game is Open in &lt;launcher&gt; (Game Details and the right-click menu open the same Steam page). A
    /// game's store details are its game info, as Settings' Refresh All Game Info says, never its "metadata".
    /// </summary>
    [Fact]
    public void RetiredNames_AreGone()
    {
        var retired = new Regex(@"Quit TrayTrigger|Open in Steam Library|window's Exit button|Poster (&|&amp;) Metadata|\b[Rr]efresh(ing|ed)? metadata\b|poster & metadata|re-match metadata|metadata and poster");
        var files = Sources("*.cs").Concat(Sources("*.xaml")).Concat(Sources("*.md").Where(f => f.StartsWith("Help/")));
        var offenders = Offenders(files, retired);
        Assert.True(offenders.Count == 0,
            "Write Exit TrayTrigger, Open in <launcher> and game info. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A link (HelpLinkButton) is sentence case, so it starts with a capital: "Clear", "Learn more", not "clear".
    /// </summary>
    [Fact]
    public void Links_StartWithACapital()
    {
        var link = new Regex(@"<Button\b[^>]*HelpLinkButton[^>]*>|<Button\b[^>]*>\s*<Button\.Style>\s*<Style[^>]*HelpLinkButton", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in link.Matches(text))
            {
                var label = Regex.Match(m.Value, @"\bContent=""([^""{]+)""");
                if (label.Success && char.IsLower(label.Groups[1].Value[0]))
                    offenders.Add($"{file}:{LineOf(text, m.Index)}  {label.Groups[1].Value}");
            }
        }
        Assert.True(offenders.Count == 0, "Start a link with a capital. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// "—" is the one mark for no value (a list column, a stat, an Activity &amp; History line). Not an en dash, not "(none)".
    /// </summary>
    [Fact]
    public void NoValue_IsAnEmDash()
    {
        var other = new Regex(@"""(\\u2013|–|\(none\))""|FallbackValue=(–|-)[,}]");
        var offenders = Offenders(Sources("*.cs").Concat(Sources("*.xaml")), other);
        Assert.True(offenders.Count == 0, "Show \"—\" for no value. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void ButtonsAndMenuItems_AreTitleCase()
    {
        var tag = new Regex(@"<(Button|MenuItem)\b([^>]*)>", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in tag.Matches(text))
            {
                string attributes = m.Groups[2].Value;
                if (attributes.Contains("HelpLinkButton")) continue;
                var label = Regex.Match(attributes, m.Groups[1].Value == "Button" ? @"\bContent=""([^""{]+)""" : @"\bHeader=""([^""{]+)""");
                if (!label.Success || IsTitleCase(label.Groups[1].Value)) continue;
                offenders.Add($"{file}:{LineOf(text, m.Index)}  {label.Groups[1].Value}");
            }
        }

        Assert.True(offenders.Count == 0,
            "A button or menu item is Title Case (links stay sentence case). Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void DialogButtonsAndTitles_AreTitleCase()
    {
        var button = new Regex(@"\b(?:confirmText|cancelText|primaryText|secondaryText):\s*""([^""]+)""");
        var title = new Regex(@"ModernDialog\.\w+\(\s*[^,()]*(?:\([^()]*\))?[^,()]*,\s*""([^""]+)""", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.cs"))
        {
            string text = Read(file);
            foreach (Match m in button.Matches(text).Concat(title.Matches(text)))
            {
                if (!IsTitleCase(m.Groups[1].Value)) offenders.Add($"{file}:{LineOf(text, m.Index)}  {m.Groups[1].Value}");
            }
        }

        Assert.True(offenders.Count == 0,
            "A dialog's title and buttons are Title Case. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void NoLabel_UsesTheEllipsisCharacter()
    {
        // A letter right before "…" is a label ("Searching…"); "…" on its own marks text cut short.
        var offenders = Offenders(Sources("*.cs").Concat(Sources("*.xaml")), new Regex(@"\p{L}…"));

        Assert.True(offenders.Count == 0,
            "Write a label's ellipsis as three dots (\"...\"). Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Text_UsesTheSharedTextRoles()
    {
        // Text written out in place with the size, weight and colour of a role in App.xaml: the drift that left one
        // Game Details heading blue and the rest grey, and System's card titles larger than Settings'.
        var roles = new (string Size, string Weight, string Brush, string Style)[]
        {
            ("FontSizeSubhead", "SemiBold", "BrushTextPrimary", "CardTitle"),
            ("FontSizeBody", "SemiBold", "BrushTextPrimary", "StrongText"),
            ("FontSizeBody", "SemiBold", "BrushTextMuted", "FieldLabel"),
            ("FontSizeBody", "SemiBold", "BrushTextSecondary", "CardLabel"),
            ("FontSizeBody", "SemiBold", "BrushAccentText", "SectionLabel"),
        };
        var tag = new Regex(@"<TextBlock\b([^>]*)>", RegexOptions.Singleline);
        var offenders = new List<string>();
        foreach (var file in Sources("*.xaml").Where(f => f != "App.xaml"))
        {
            string text = Read(file);
            foreach (Match m in tag.Matches(text))
            {
                string a = m.Groups[1].Value;
                if (a.Contains("Style=")) continue;
                string at = $"{file}:{LineOf(text, m.Index)}";
                // A badge's words: BadgeText sets their size and weight, the badge its colour.
                if (a.Contains("{DynamicResource FontSizeBadge}") && Regex.IsMatch(a, @"\bFontWeight=""(SemiBold|Bold)"""))
                    offenders.Add($"{at}  BadgeText");
                // SectionLabel is for a literal capitalised header; a bound value in the accent is something else.
                bool literalCaps = Regex.IsMatch(a, @"\bText=""[A-Z](?:[A-Z0-9 '/-]|&amp;){3,}""");
                foreach (var r in roles)
                {
                    if (r.Style == "SectionLabel" && !literalCaps) continue;
                    if (a.Contains($"{{DynamicResource {r.Size}}}") && a.Contains($"FontWeight=\"{r.Weight}\"") && a.Contains($"{{DynamicResource {r.Brush}}}"))
                        offenders.Add($"{at}  {r.Style}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "Use the text role from App.xaml (Style=\"{StaticResource ...}\") instead of writing it out. Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void CardTitles_AreTitleCase()
    {
        // Dialog cards, page cards and the sub-headings in them; whichever order the attributes are in.
        var block = new Regex(@"<TextBlock\b[^>]*Style=""\{StaticResource (?:CardTitle|CardHeaderTitle|CardSubLabel)\}""[^>]*>", RegexOptions.Singleline);
        var text = new Regex(@"\bText=""([^""{]+)""");
        var offenders = Sources("*.xaml")
            .SelectMany(f => { string t = Read(f); return block.Matches(t).Select(m => (f, t, m: text.Match(t, m.Index, m.Length))).Where(x => x.m.Success); })
            .Where(x => !IsTitleCase(x.m.Groups[1].Value))
            .Select(x => $"{x.f}:{LineOf(x.t, x.m.Index)}  {x.m.Groups[1].Value}")
            .ToList();

        Assert.True(offenders.Count == 0, "A card title is Title Case. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// What reaches the screen says "put back", never "revert"; parts of one line are separated by "·", with "•" only starting
    /// a list's line; and spelling is American ("color"), except in the words Smart Search listens for.
    /// </summary>
    [Fact]
    public void OnScreenText_KeepsToOneVocabulary()
    {
        var spoken = new[] { "Services/Ask/AskText.cs", "Services/Ask/AskHelp.cs" };
        var files = Sources("*.xaml").Concat(Sources("*.cs").Where(f => !spoken.Contains(f.Replace('\\', '/')) && !f.Contains("Diagnostics")));
        var retired = new Regex(@"""[^""]*(\b[Rr]evert(s|ed|ing)?\b|[Cc]olour)[^""]*""|""[^""]*(\S|\})\s+•\s+\S[^""]*""|""\s+(•|&#x2022;)\s+[^""]*""");
        var offenders = Offenders(files, retired).Where(o => !LogLine.IsMatch(o)).ToList();
        Assert.True(offenders.Count == 0, "Write put back, \"·\" between parts of a line, and color. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>A mouse-over of one sentence has no full stop; one of several has them all.</summary>
    [Fact]
    public void MouseOvers_EndOneWay()
    {
        var tip = new Regex(@"(?:\bToolTip=""|Property=""ToolTip"" Value="")([^""{][^""]*)""");
        var offenders = Sources("*.xaml").SelectMany(f => tip.Matches(Read(f)).Select(m => (f, Text: m.Groups[1].Value)))
            .Where(x => !x.Text.EndsWith("...", StringComparison.Ordinal) && x.Text.EndsWith('.') != x.Text.Contains(". ", StringComparison.Ordinal))
            .Select(x => $"{x.f}  {x.Text}").ToList();
        Assert.True(offenders.Count == 0, "Leave the full stop off a one-sentence mouse-over; end each sentence of a longer one. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>The PC Checks rows' buttons and Play Stats' small charts are named in code, where the page checks don't look.</summary>
    [Fact]
    public void LabelsWrittenInCode_AreTitleCase()
    {
        var label = new Regex(@"(?:StutterAction\.\w+,|new PlayStatsHabitChart\(|\.Button\(|new AskButton\(|ConfirmLabel = (?:\w+ \? ""[^""]+"" : )?|AskSourceKind\.Setting =>)\s*""([A-Z][^""]+)""|Group\.\w+ => ""([^""]+)""");
        var found = Sources("*.cs").SelectMany(f => label.Matches(Read(f)).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)).ToList();
        Assert.Contains("Here's How", found);
        Assert.Contains("Day of the Week", found);
        Assert.Contains("Similar Names", found);
        // Smart Search's buttons too (docs/search-standard.md, rule 7).
        Assert.Contains("Show More", found);
        Assert.Contains("Show Setting", found);
        Assert.Contains("Close It", found);
        Assert.DoesNotContain(found, l => !IsTitleCase(l));
    }

    [Theory]
    [InlineData("Put Back Settings Now", true)]
    [InlineData("Open the Steam Store Page", true)]
    [InlineData("All Cores (Windows Default)", true)]
    [InlineData("S_kip for Now", true)]
    [InlineData("Change match...", false)]
    [InlineData("Close anyway", false)]
    public void TitleCaseCheck_ReadsLabelsTheWayItShould(string label, bool expected) =>
        Assert.Equal(expected, IsTitleCase(label));

    /// <summary>
    /// Every word after the first starts with a capital, a digit or a symbol, except the small words.
    /// A part in brackets is a note, not the command, and is not checked.
    /// </summary>
    private static bool IsTitleCase(string label)
    {
        if (NotCommands.Contains(label)) return true;
        string command = Regex.Replace(label, @"\([^)]*\)", string.Empty).Replace("_", string.Empty);
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Skip(1).All(w => SmallWords.Contains(w) || LowerCaseNames.Contains(w) || !char.IsLower(w[0]));
    }

    // Lines that write to the debug log, which a user reads only when sending it in: not held to the app's wording.
    private static readonly Regex LogLine = new(@"LoggingService|\.(Info|Warn|Error|Verbose|Swallowed)\(");

    private static List<string> UserText(Regex pattern) =>
        Offenders(Sources("*.cs").Concat(Sources("*.xaml")), pattern).Where(line => !LogLine.IsMatch(line)).ToList();

    /// <summary>A count is a real plural ("1 game", "3 games": EnglishText.Count), never "game(s)".</summary>
    [Fact]
    public void Counts_AreRealPlurals()
    {
        var offenders = UserText(new Regex(@"""[^""]*\w\(e?s\)"));
        Assert.True(offenders.Count == 0, "Use EnglishText.Count(n, \"game\") instead of \"game(s)\". Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>A message ends in a full stop, never "!".</summary>
    [Fact]
    public void Messages_HaveNoExclamationMarks()
    {
        var offenders = UserText(new Regex(@"[A-Za-z)]!(""|\s\()"));
        Assert.True(offenders.Count == 0, "End the message with a full stop. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>Steam's number for a game is "Steam App ID" in everything a user reads.</summary>
    [Fact]
    public void SteamAppId_IsSpelledOneWay()
    {
        // A message box's title is user text too: "Invalid App ID" got past the label check once.
        var offenders = UserText(new Regex(@"""[^""]*Steam AppI[Dd]\b|(Text|Content|Header|ToolTip|Title)=""[^""{]*\bAppI[Dd]\b|(Show(Warning|Info)|Confirm\w*|PromptChoice)\([^,]+, ""[^""]*(?<!Steam )App ID"));
        Assert.True(offenders.Count == 0, "Write \"Steam App ID\". Found:\n" + string.Join('\n', offenders));
    }

    // Text these files build goes only to the log or the diagnostic report; it isn't held to the failure wording below.
    private static readonly string[] LogOnlyText =
    [
        "Services/ShellOpen.cs", "Services/DlssProbeService.cs", "Services/BattleNetScannerService.cs", "Services/NvApi.cs",
        // The words people type into Smart Search, read and never shown.
        "Services/Ask/AskText.cs",
    ];

    /// <summary>
    /// A failure reads one way (ui-card-standard.md, Wording): it starts "Couldn't ..." (or "can't" for what isn't
    /// possible), points to the log as "The log has the details." and is in TrayTrigger's own words, never .NET's
    /// exception text: the log line beside it keeps that. "X failed." is the old form too, and a network failure says
    /// "Check your internet connection", not "Check your connection".
    /// </summary>
    [Fact]
    public void Failures_ReadOneWay()
    {
        var offenders = UserText(new Regex(@"""[^""]*\b(Could not|could not|Cannot|cannot|Failed to|failed to|Unable to|unable to)\b|""[^""]*(see the log|check the log|\(see log\)|Something went wrong:|[Ff]ailed[.:]|Check your connection)|\{(ex|io)\.Message\}|\+ ex\.Message|detail: ex\.Message"))
            .Where(line => !LogOnlyText.Any(f => line.StartsWith(f + (f.Contains(':') ? " " : ":"))))
            // App's own startup log, and exceptions for code: TrayTrigger's InvalidDataExceptions are written for the user and checked by eye.
            .Where(line => !Regex.IsMatch(line, @"\bLog\(|throw new (Argument|InvalidOperation)\w*Exception\(")).ToList();
        Assert.True(offenders.Count == 0, "Write \"Couldn't ...\" and \"The log has the details.\", in TrayTrigger's words. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A status line is a sentence: it ends with a full stop, or "..." while something is still running. A game,
    /// tool or collection it names is in quotes ("Launched "Hades"."), as the failures are. The Tools page sets its
    /// line through CommitChanges, and a line built first and shown later (the DLSS Override's) is held to the same:
    /// any message naming a card quotes it, except a Windows file dialog's title.
    /// </summary>
    [Fact]
    public void StatusLines_AreSentences()
    {
        var unfinished = UserText(new Regex(@"(StatusMessage = |ShowProblem\()\$?""[^""]*[^.!?""]""\)?;|CommitChanges\(.*(?:[^.!?""\\]|\\"")""\s*[):]"))
            .Where(line => !line.Contains("\"Ready\"")).ToList();
        var bareName = UserText(new Regex(@"(?<!Title = )\$""[^""]*[ (:]\{(card|cards\[0\])\.Name\}"));
        Assert.True(unfinished.Count == 0 && bareName.Count == 0,
            "End a status line with a full stop and quote the name. Found:\n" + string.Join('\n', unfinished.Concat(bareName)));
    }

    /// <summary>A failure on a page's status line is shown with ShowProblem, so it is in the problem colour (the StatusLine style).</summary>
    [Fact]
    public void StatusLineFailures_UseShowProblem()
    {
        var offenders = UserText(new Regex(@"StatusMessage = \$?""Couldn't"));
        Assert.True(offenders.Count == 0, "Use ShowProblem(...) for a failure. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A command is named for the label that runs it, so code and screen say the same thing: a "Put Back ..." or
    /// "Remove ..." button or menu item binds a PutBack... or Remove... command, never Restore, Reset or Delete.
    /// </summary>
    [Fact]
    public void Commands_AreNamedLikeTheirLabels()
    {
        var mismatched = new Regex(@"(Header|Content)=""(Put Back|Remove)[^""]*""[^>]*Command=""\{Binding (\w+\.)*(Restore|Reset|Delete)\w*Command\}""");
        var offenders = Offenders(Sources("*.xaml"), mismatched);
        Assert.True(offenders.Count == 0, "Name the command for its label (PutBack..., Remove...). Found:\n" + string.Join('\n', offenders));
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;
}
