using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// The 2.1.0 consistency baseline: rules that started on the Settings page and now hold on every page and dialog,
/// so a new page can't bring back a one-off. See docs/ui-card-standard.md.
/// </summary>
public class ConsistencyGuardTests
{
    private static int LineOf(string text, int index) => text[..index].Count(c => c == '\n') + 1;

    /// <summary>
    /// Link-style text opens Help or a web page. Anything that does something (Copy Details, Refresh, Randomize, Save
    /// Current..., Clear, Show All 14 Games, See It in Play Stats) is a button, with no exceptions: a name or a figure that
    /// opens something is plain, with its button beside it or nearby. Link style is HelpLinkButton, a style based on it,
    /// accent-coloured words on a ghost button, or a Hyperlink.
    /// </summary>
    [Fact]
    public void LinkStyle_OnlyOpensHelpOrAPage()
    {
        var link = new Regex(@"<Button\b[^>]*HelpLinkButton[^>]*>", RegexOptions.Singleline);
        var accentGhost = new Regex(@"<Button\b(?=[^>]*ModernGhostButton)(?=[^>]*BrushAccentText)[^>]*>", RegexOptions.Singleline);
        // Game Details' store pages, PCGamingWiki, SteamDB, the game's website and its Steam news, opened in the browser.
        var webPage = new Regex(@"Command=""\{Binding (?:DataContext\.)?Open(?:StorePage|PcGamingWiki|SteamDb|Website|NewsHub|NewsUrl)Command\b");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in link.Matches(text))
            {
                // CollectionsDialog and QuickInputDialog name their footer link in code; its Command is in the XAML.
                if (m.Value.Contains("HelpCommands.")) continue;
                // The update dialog's release notes and GitHub page, opened in the browser from code.
                if (file == "Views/UpdateDialog.xaml" && Regex.IsMatch(m.Value, @"Click=""On(FullNotes|ViewOnGitHub)Click""")) continue;
                found.Add($"{file}:{LineOf(text, m.Index)}");
            }
            // A style built on the link look is the link look too: the filter's Clear was one.
            foreach (Match m in new Regex(@"BasedOn=""\{StaticResource HelpLinkButton\}""").Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (a style based on HelpLinkButton)");
            // A link in a line of text: Help by its style (InlineHelpLink's command), or a web page.
            foreach (Match m in new Regex(@"<Hyperlink\b[^>]*>", RegexOptions.Singleline).Matches(text))
            {
                bool help = m.Value.Contains("InlineHelpLink") && (!m.Value.Contains("Command=") || m.Value.Contains("HelpCommands."));
                bool web = m.Value.Contains("HelpCommands.OpenUrl") || m.Value.Contains("OpenRawgPageCommand") || webPage.IsMatch(m.Value)
                    // The picker's "Data from ..." credit, opened in the browser from code.
                    || (file == "Views/GameMatchPickerDialog.xaml" && m.Value.Contains("Click=\"AttributionLink_Click\""));
                if (!help && !web) found.Add($"{file}:{LineOf(text, m.Index)} (a Hyperlink that doesn't open Help or a web page)");
            }
            foreach (Match m in accentGhost.Matches(text))
            {
                // Game Details' info source chip opens a menu, which its chevron says.
                if (webPage.IsMatch(m.Value) || m.Value.Contains("x:Name=\"SourceButton\"")) continue;
                found.Add($"{file}:{LineOf(text, m.Index)} (accent words on a ghost button)");
            }
        }
        Assert.True(found.Count == 0, "Make an action a button (ModernOutlineButton); link style only opens Help or a web page. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A Help link names what it opens ("How Tools work", "About HDR", "Getting the free keys"), never a bare "Learn more".
    /// The one exception: each tweak and profile row's own "Learn more" on System, at the end of the row's description.
    /// </summary>
    [Fact]
    public void HelpLinks_NameTheirTopic()
    {
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in new Regex(@"<Button\b[^>]*HelpLinkButton[^>]*>", RegexOptions.Singleline).Matches(text))
                if (!m.Value.Contains("Content=") && !m.Value.Contains("x:Name=\"LearnMoreButton\""))
                    found.Add($"{file}:{LineOf(text, m.Index)} (no words)");
            foreach (Match m in new Regex(@">\s*Learn(?:&#160;| )more\s*<|Content=""Learn more""").Matches(text))
                if (!(file == "Views/SystemView.xaml" && text.Substring(Math.Max(0, m.Index - 300), 300).Contains("{Binding HelpTopicId}")))
                    found.Add($"{file}:{LineOf(text, m.Index)} (Learn more)");
        }
        Assert.True(found.Count == 0, "Give each Help link words that name its topic. Found:\n" + string.Join('\n', found));
    }

    /// <summary>One Help page, one "How ..." label: "How a game is launched" everywhere, not "How launching works" in one place.</summary>
    [Fact]
    public void AHelpTopic_HasOneHowLabel()
    {
        var labels = new Dictionary<string, HashSet<string>>();
        void Add(string topic, string label)
        {
            if (!label.StartsWith("How ", StringComparison.Ordinal)) return;
            (labels.TryGetValue(topic, out var set) ? set : labels[topic] = new HashSet<string>()).Add(label);
        }
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in new Regex(@"<Hyperlink\b([^>]*)>([^<]+)</Hyperlink>").Matches(text))
                if (Regex.Match(m.Groups[1].Value, @"CommandParameter=""([a-z]+/[a-z_-]+)(?:#[a-z0-9-]+)?""") is { Success: true } p) Add(p.Groups[1].Value, m.Groups[2].Value.Trim());
            foreach (Match m in new Regex(@"<Button\b[^>]*HelpLinkButton[^>]*>", RegexOptions.Singleline).Matches(text))
                if (Regex.Match(m.Value, @"CommandParameter=""([a-z]+/[a-z_-]+)(?:#[a-z0-9-]+)?""") is { Success: true } p &&
                    Regex.Match(m.Value, @"Content=""([^""{]+)""") is { Success: true } c) Add(p.Groups[1].Value, c.Groups[1].Value);
        }
        var found = labels.Where(kv => kv.Value.Count > 1).Select(kv => $"{kv.Key}: {string.Join(" / ", kv.Value)}").ToList();
        Assert.True(found.Count == 0, "Use the same words for every \"How ...\" link to one Help page. Found:\n" + string.Join('\n', found));
    }

    private static readonly string[] Pages =
        ["Views/LibraryView.xaml", "Views/ToolsView.xaml", "Views/PlayStatsView.xaml", "Views/ActivityView.xaml",
         "Views/SettingsView.xaml", "Views/SystemView.xaml", "Views/AboutView.xaml"];

    /// <summary>Every page's title and the line under it are the shared PageTitle and PageSubtitle, not a copy of their settings.</summary>
    [Fact]
    public void EveryPage_UsesThePageTitleStyles()
    {
        var found = new List<string>();
        foreach (string file in Pages)
        {
            string text = Read(file);
            if (!text.Contains("Style=\"{StaticResource PageTitle}\"") || !text.Contains("Style=\"{StaticResource PageSubtitle}\""))
                found.Add(file);
        }
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in new Regex(@"<TextBlock\b(?![^>]*Style=)[^>]*FontSize=""\{DynamicResource FontSizeHeading\}""[^>]*FontWeight=""Normal""", RegexOptions.Singleline).Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (a hand-made title)");
        }
        Assert.True(found.Count == 0, "Use PageTitle and PageSubtitle for a page's title, and DialogTitle for a dialog's. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// The pages that aren't made of cards (Library, Tools, Activity &amp; History, Play Stats) have their Help link at the end of
    /// the line under the page's title, one place to look. Settings, System and About put theirs in each card's header line.
    /// </summary>
    [Theory]
    [InlineData("Views/LibraryView.xaml")]
    [InlineData("Views/ToolsView.xaml")]
    [InlineData("Views/ActivityView.xaml")]
    [InlineData("Views/PlayStatsView.xaml")]
    public void APageWithoutCards_HasItsHelpLinkUnderItsTitle(string file)
    {
        var line = new Regex(@"<TextBlock Style=""\{StaticResource PageSubtitle\}"">(.*?)</TextBlock>", RegexOptions.Singleline).Match(Read(file));
        Assert.True(line.Success && line.Groups[1].Value.Contains("InlineHelpLink"),
            $"End the line under {file}'s title with the page's Help link (an InlineHelpLink).");
    }

    /// <summary>An empty page or list says so with the shared EmptyStateIcon, EmptyStateTitle and EmptyStateText.</summary>
    [Fact]
    public void EmptyStates_UseTheSharedStyles()
    {
        var found = new List<string>();
        var handMade = new Regex(@"<TextBlock\b(?![^>]*Style=)[^>]*FontSize=""\{DynamicResource FontSize(?:Display|Title)\}""[^>]*HorizontalAlignment=""Center""", RegexOptions.Singleline);
        foreach (string file in Pages)
        {
            string text = Read(file);
            foreach (Match m in handMade.Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)}");
        }
        Assert.True(found.Count == 0, "Build an empty state from EmptyStateIcon, EmptyStateTitle and EmptyStateText. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Every dialog window's title is DialogTitle. A message box (ModernDialog) has its question beside its icon instead, and
    /// Game Details and Edit Tool have the name large over their picture (a game's banner, a tool's icon) instead.
    /// </summary>
    [Fact]
    public void EveryDialogWindow_UsesDialogTitle()
    {
        string[] notTitled = ["Views/ModernDialog.xaml", "Views/GameDetailsDialog.xaml", "Views/ToolEditDialog.xaml"];
        var found = Sources("*Dialog.xaml").Where(f => !notTitled.Contains(f) && !Read(f).Contains("Style=\"{StaticResource DialogTitle}\"")).ToList();
        Assert.True(found.Count == 0, "Give the dialog's title the DialogTitle style. Missing in:\n" + string.Join('\n', found));
    }

    /// <summary>One card look on every page: PageCard. A page keeping its own copy is how Activity's cards came to sit further apart.</summary>
    [Fact]
    public void PageCards_UseTheSharedStyle()
    {
        var found = new List<string>();
        foreach (string file in Pages)
        {
            string text = Read(file);
            foreach (Match m in new Regex(@"<Style x:Key=""\w*Card"" TargetType=""Border"">").Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (its own card style)");
            // A game's own card in the Library (CardBorder) is a tile in a grid, not a page card.
            foreach (Match m in new Regex(@"<Border\b(?![^>]*Style=)(?![^>]*x:Name=""CardBorder"")[^>]*CornerRadius=""\{DynamicResource RadiusCard\}""[^>]*Background=""\{DynamicResource BrushSurface\}""", RegexOptions.Singleline).Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (a hand-made card)");
        }
        Assert.True(found.Count == 0, "Use Style=\"{StaticResource PageCard}\" for a card on a page. Found:\n" + string.Join('\n', found));
    }

    /// <summary>A card inside a dialog is DialogCard, not 27 written-out copies of it (Game Details, Edit Game, Edit Tool).</summary>
    [Fact]
    public void DialogCards_UseTheSharedStyle()
    {
        var found = new List<string>();
        foreach (string file in Sources("*.xaml").Where(f => f != "App.xaml"))
        {
            string text = Read(file);
            // A flyout or the search panel shares the colour but is a floating panel, not a card: a card is the
            // colour with the dialog card's padding.
            foreach (Match m in new Regex(@"<Border\b(?=[^>]*BrushDialogCard)(?=[^>]*DialogCardPadding)[^>]*>", RegexOptions.Singleline).Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)}");
            foreach (Match m in new Regex(@"<Style\b[^>]*TargetType=""Border""[^>]*>(?:(?!</Style>).)*BrushDialogCard(?:(?!</Style>).)*DialogCardPadding", RegexOptions.Singleline).Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (its own card style)");
        }
        Assert.True(found.Count == 0, "Use Style=\"{StaticResource DialogCard}\" for a card in a dialog. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A line or two of grey text is DescriptionText (secondary) or HintText (muted), not its size and colour written
    /// out; so is the line under a dialog's title, where four dialogs had their own copy.
    /// </summary>
    [Fact]
    public void WrappingGreyText_UsesDescriptionOrHintText()
    {
        var tag = new Regex(@"<TextBlock\b([^>]*)>", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml").Where(f => f != "App.xaml"))
        {
            string text = Read(file);
            foreach (Match m in tag.Matches(text))
            {
                string a = m.Groups[1].Value;
                if (a.Contains("Style=") || a.Contains("FontWeight=") || !a.Contains("{DynamicResource FontSizeBody}")) continue;
                if (!a.Contains("{DynamicResource BrushTextSecondary}") && !a.Contains("{DynamicResource BrushTextMuted}")) continue;
                if (a.Contains(@"TextWrapping=""Wrap""")) found.Add($"{file}:{LineOf(text, m.Index)}");
            }
            foreach (Match m in new Regex(@"Style=""\{StaticResource DialogTitle\}""[^>]*>\s*<TextBlock\b(?![^>]*Style=""\{StaticResource DescriptionText\}"")[^>]*>", RegexOptions.Singleline).Matches(text))
                found.Add($"{file}:{LineOf(text, m.Index)} (the line under the dialog title)");
        }
        Assert.True(found.Count == 0, "Use DescriptionText or HintText for grey text that wraps. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A tag or badge (a small rounded box around a word or a count) takes TagPadding, or TagPaddingCompact on a small
    /// poster. Before this, about 40 tags came in eleven paddings.
    /// </summary>
    [Fact]
    public void Tags_TakeTheTagPadding()
    {
        // A tag is narrow and low: at most 8 across and 2 down. A text box drawn in a Border (the hotkey box) is wider.
        var tag = new Regex(@"<Border\b[^>]*RadiusSmall[^>]*\bPadding=""[1-8](?:\.\d+)?,(\d+(?:\.\d+)?)""[^>]*>", RegexOptions.Singleline);
        var setter = new Regex(@"<Setter Property=""Padding"" Value=""[1-8](?:\.\d+)?,(\d+(?:\.\d+)?)""/>");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in tag.Matches(text))
                if (double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 2) found.Add($"{file}:{LineOf(text, m.Index)}");
            foreach (Match s in new Regex(@"<Style\b[^>]*TargetType=""Border""[^>]*>.*?</Style>", RegexOptions.Singleline).Matches(text))
                if (s.Value.Contains("RadiusSmall") && setter.Match(s.Value) is { Success: true } p
                    && double.Parse(p.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 2)
                    found.Add($"{file}:{LineOf(text, s.Index)} (a tag style)");
        }
        Assert.True(found.Count == 0, "Give a tag Padding=\"{StaticResource TagPadding}\" (TagPaddingCompact on a small poster). Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Every checkbox, dropdown and text box takes a style: its own Style, a style of its own based on a shared one,
    /// or an unkeyed style for its kind in the file (Settings' poster details list). App.xaml has no unkeyed style for
    /// these, so one with none is drawn as Windows' plain control, as three of Edit Game's screen options were.
    /// </summary>
    [Fact]
    public void Controls_TakeAStyle()
    {
        var found = new List<string>();
        foreach (string file in Sources("*.xaml").Where(f => f != "App.xaml"))
        {
            string text = Read(file);
            foreach (string kind in new[] { "CheckBox", "ComboBox", "TextBox" })
            {
                // An unkeyed style for this kind in the file covers the controls under it; trust the file then.
                if (Regex.IsMatch(text, $@"<Style TargetType=""{kind}""(?![^>]*x:Key)[^>]*>")) continue;
                foreach (Match m in new Regex($@"<{kind}(?=[\s/>])([^>]*)>", RegexOptions.Singleline).Matches(text))
                {
                    if (m.Groups[1].Value.Contains("Style=")) continue;
                    // Script Test Run's output: a read-only log in the code font, drawn as one on purpose.
                    if (file == "Views/ScriptTestResultDialog.xaml" && m.Groups[1].Value.Contains(@"x:Name=""OutputBox""")) continue;
                    if (text.AsSpan(m.Index + m.Length).TrimStart().StartsWith($"<{kind}.Style>", StringComparison.Ordinal)) continue;
                    found.Add($"{file}:{LineOf(text, m.Index)}  {kind}");
                }
            }
        }
        Assert.True(found.Count == 0, "Give the control a style (ModernCheckBox, ModernComboBox, ModernTextBox). Found:\n" + string.Join('\n', found));
    }

    /// <summary>Every floating panel (flyouts, toasts, the search) casts the same shadow.</summary>
    [Fact]
    public void FloatingShadows_AreAllTheSame()
    {
        const string standard = "<DropShadowEffect BlurRadius=\"16\" ShadowDepth=\"4\" Opacity=\"0.5\" Color=\"{DynamicResource ColorFloatingShadow}\"/>";
        // App.xaml's FloatingShadowEffect, the one FloatingSurface casts, is the same shadow with its key.
        const string shared = "<DropShadowEffect x:Key=\"FloatingShadowEffect\" BlurRadius=\"16\" ShadowDepth=\"4\" Opacity=\"0.5\" Color=\"{DynamicResource ColorFloatingShadow}\"/>";
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in new Regex(@"<DropShadowEffect\b[^>]*/>").Matches(text))
                if (m.Value != standard && m.Value != shared) found.Add($"{file}:{LineOf(text, m.Index)}");
        }
        Assert.True(found.Count == 0, $"Use the one floating shadow, {standard}. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Text is Normal or SemiBold. Bold and Medium were one-offs (About's Help topic groups, Library's HIDDEN tag, Game
    /// Details' scores and chips), each a little louder or quieter than the same kind of text elsewhere.
    /// </summary>
    [Fact]
    public void FontWeights_AreNormalOrSemiBold()
    {
        var weight = new Regex(@"\bFontWeight=""(?!Normal""|SemiBold""|\{)([^""]*)""");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in weight.Matches(text)) found.Add($"{file}:{LineOf(text, m.Index)}  {m.Groups[1].Value}");
        }
        Assert.True(found.Count == 0, "Use FontWeight Normal or SemiBold. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A dialog's footer buttons (the ones Enter and Esc press) are one size, ButtonPaddingDialog, as wide as their
    /// words (no MinWidth), 8 apart. Before this, they came in four sizes and with gaps of 8 and 10. Game Details' Close
    /// keeps 12 to the status text beside it, which is not a button.
    /// </summary>
    [Fact]
    public void DialogFooterButtons_AreOneSize()
    {
        var footer = new Regex(@"<Button\b(?=[^>]*\bIs(?:Default|Cancel)=""True"")(?=[^>]*Modern\w+Button)[^>]*>", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml").Where(f => f.StartsWith("Views/", StringComparison.Ordinal) && f.EndsWith("Dialog.xaml", StringComparison.Ordinal)))
        {
            string text = Read(file);
            foreach (Match m in footer.Matches(text))
            {
                string a = m.Value;
                var margin = Regex.Match(a, @"\bMargin=""([^""]*)""");
                bool gapOk = !margin.Success || margin.Groups[1].Value is "0,0,8,0" or "8,0,0,0"
                             || (file == "Views/GameDetailsDialog.xaml" && margin.Groups[1].Value == "12,0,0,0");
                if (!a.Contains(@"Padding=""{StaticResource ButtonPaddingDialog}""") || a.Contains("MinWidth=") || !gapOk)
                    found.Add($"{file}:{LineOf(text, m.Index)}");
            }
        }
        Assert.True(found.Count == 0,
            "A dialog's footer buttons take Padding=\"{StaticResource ButtonPaddingDialog}\", no MinWidth, and an 8 gap. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Why what was typed can't be used is one style everywhere, FieldErrorText: the same red, size and wrap, hidden while
    /// empty, and read out by a screen reader when it appears (Edit Game, Quick Input, Collections, Edit Tool, Edit Theme).
    /// </summary>
    [Fact]
    public void InputProblems_UseFieldErrorText()
    {
        var offenders = Offenders(Sources("*.xaml").Where(f => f.StartsWith("Views/")),
                new Regex(@"<TextBlock\b[^>]*(x:Name=""(ErrorTextBlock|InlineMessage)""|Text=""\{Binding (\w*(Error|ValidationMessage)|Message, ElementName=\w+)\}"")"))
            .Where(line => !line.Contains("StaticResource FieldErrorText")).ToList();
        Assert.True(offenders.Count == 0, "Give it Style=\"{StaticResource FieldErrorText}\". Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A launcher logo's file name is written only in Services/LauncherLogos.cs; XAML uses {views:LauncherLogo Steam}, so a
    /// renamed logo is changed in one place.
    /// </summary>
    [Fact]
    public void LauncherLogos_ComeFromOnePlace()
    {
        var offenders = Offenders(Sources("*.cs").Concat(Sources("*.xaml")).Where(f => f != "Services/LauncherLogos.cs"),
            new Regex(@"LauncherLogos/\w+\.png"));
        Assert.True(offenders.Count == 0, "Use LauncherLogos.PackUriFor or {views:LauncherLogo ...}. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A split button's ▾ half (Game Details' Play, the Library's Add Game, Tools' Add Tool) opens its menu through
    /// SplitButtonMenu, so each opens under the whole button and answers Alt+Down and F4 the same way.
    /// </summary>
    [Fact]
    public void SplitButtons_OpenTheirMenuOneWay()
    {
        // A button's start tag runs over several lines, so each tag is read whole.
        var offenders = Sources("*.xaml").Where(f => f.StartsWith("Views/"))
            .SelectMany(f => Regex.Matches(Read(f), @"<Button\b[^>]*StaticResource SplitAccentDropHalf[^>]*>")
                .Where(m => !m.Value.Contains("SplitButtonMenu.IsDrop=\"True\""))
                .Select(m => f + ": " + Regex.Replace(m.Value, @"\s+", " ")))
            .ToList();
        Assert.True(offenders.Count == 0, "Give the drop half views:SplitButtonMenu.IsDrop=\"True\". Found:\n" + string.Join('\n', offenders));
        Assert.True(Regex.Matches(Read("Views/LibraryView.xaml") + Read("Views/ToolsView.xaml"), "SplitButtonMenu.IsDrop").Count == 2,
            "The Library and Tools each have one Add split button.");
    }

    /// <summary>
    /// A menu a button opens (a split button's ▾, Game Details' ... and info source, a selection bar's More) goes through
    /// ButtonMenu.Open, which keeps it inside the window. Placing one by hand under or above a button let it run past the
    /// window's edge. A right-click menu opens at the mouse and is not this.
    /// </summary>
    [Fact]
    public void ButtonMenus_OpenOneWay()
    {
        var offenders = Offenders(Sources("*.cs").Where(f => f.StartsWith("Views/") && f != "Views/ButtonMenu.cs"),
                new Regex(@"\.Placement\s*=\s*[\w.]*PlacementMode\.(Bottom|Top|Custom)\s*;"))
            .ToList();
        Assert.True(offenders.Count == 0, "Open a button's menu with ButtonMenu.Open(menu, button). Found:\n" + string.Join('\n', offenders));

        // A popup that opens under something is placed in code too (ButtonMenu.InsideTheWindow, or FilterFlyout's own
        // right-aligned callback). A ComboBox template's PART_Popup is as wide as its box and stays as WPF places it.
        var popups = Sources("*.xaml").Where(f => f.StartsWith("Views/"))
            .SelectMany(f => Regex.Matches(Read(f), @"<Popup\b[^>]*>")
                .Where(m => !m.Value.Contains("Placement=\"Custom\"") && !m.Value.Contains("x:Name=\"PART_Popup\""))
                .Select(m => f + ": " + Regex.Replace(m.Value, @"\s+", " ")))
            .ToList();
        Assert.True(popups.Count == 0,
            "Give the popup Placement=\"Custom\" and ButtonMenu.InsideTheWindow(...) as its CustomPopupPlacementCallback. Found:\n" + string.Join('\n', popups));
    }

    /// <summary>
    /// Every page's header has one shape (ui-card-standard.md): the title line holds the title and, on its right, the
    /// page's action or status; the subtitle runs under them across the width. So the title line ends before the subtitle.
    /// </summary>
    [Fact]
    public void PageHeaders_HaveOneShape()
    {
        var pages = Sources("*.xaml").Where(f => f.StartsWith("Views/") && Read(f).Contains("StaticResource PageTitle}")).ToList();
        Assert.True(pages.Count >= 7, "Expected the seven sidebar pages to have a PageTitle.");
        var offenders = pages
            .Where(f => Regex.Match(Read(f), @"StaticResource PageTitle\}(?<between>[\s\S]*?)StaticResource PageSubtitle\}") is not { Success: true } m
                        || !m.Groups["between"].Value.Contains("</DockPanel>"))
            .ToList();
        Assert.True(offenders.Count == 0,
            "Put the title and its right-hand item in one DockPanel, with the subtitle under it, as on the Library. Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// A control sits in the same place on every page (ui-card-standard.md). The filter button is in the row under the header:
    /// after Sort where there is one, else right after the tabs. Play Stats had it at the header's top right, where nobody looked.
    /// </summary>
    [Fact]
    public void FilterButtons_SitAfterSortOrTheTabs_NeverInTheHeader()
    {
        var pages = Sources("*.xaml").Where(f => f.StartsWith("Views/") && Read(f).Contains("<views:FilterFlyout ")).ToList();
        Assert.Equal(3, pages.Count);
        foreach (string file in pages)
        {
            string text = Read(file);
            int at = text.IndexOf("<views:FilterFlyout ", StringComparison.Ordinal);
            Assert.True(at > text.IndexOf("StaticResource PageSubtitle}", StringComparison.Ordinal), $"{file}: the filter button is in the page's header.");
            string before = text[..at];
            int sort = before.LastIndexOf("SortBar\"", StringComparison.Ordinal), tabs = before.LastIndexOf("SegmentedTabButton}", StringComparison.Ordinal);
            Assert.True(text.Contains("SortBar\"") ? sort > 0 : tabs > 0, $"{file}: put the filter button after Sort, or after the tabs on a page with no sort.");
            Assert.True(at - Math.Max(sort, tabs) < 1500, $"{file}: the filter button isn't beside Sort or the tabs.");
        }
    }

    /// <summary>A box that filters is the app's SearchBox, with its clear x, on a page and in a dialog alike.</summary>
    [Fact]
    public void FilterBoxes_AreTheSharedOne()
    {
        var found = Offenders(Sources("*.xaml"), new Regex(@"Tag=""Filter "));
        Assert.True(found.Count == 0, "Use views:SearchBox for a filter box. Found:\n" + string.Join('\n', found));
    }

    /// <summary>A dialog's Help link is at the left end of its footer, not among the buttons.</summary>
    [Fact]
    public void DialogFooterHelpLinks_AreAtTheLeft()
    {
        var amongButtons = new Regex(@"HelpLinkButton\}[^>]*>\s*<Button\b[^>]*ButtonPaddingDialog", RegexOptions.Singleline);
        var found = Sources("*Dialog.xaml").SelectMany(f => amongButtons.Matches(Read(f))
            .Where(m => !Regex.IsMatch(Read(f)[..m.Index][Read(f)[..m.Index].LastIndexOf('<')..] + m.Value[..m.Value.IndexOf('>')], @"DockPanel\.Dock=""Left"""))
            .Select(m => $"{f}:{LineOf(Read(f), m.Index)}")).ToList();
        Assert.True(found.Count == 0, "Dock the footer's Help link at the left. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// One thing, one name: a button that opens a page of Windows Settings is that page's name ("Graphics Settings", not "Open
    /// Graphics Settings"), a button has no typed "+", and what only asks yes or no has no "...".
    /// </summary>
    [Fact]
    public void ButtonLabels_NameTheSameThingTheSameWay()
    {
        var odd = new Regex(@"""Open (?:Graphics|Display|Power|Taskbar|Core Isolation)\b[^""]*""|(?:Content|Header)=""\+ |""(?:Reset to Defaults|Restart|Shut Down)\.\.\.""|""Untick All""|""Choose Image\.\.\.""");
        var found = Offenders(Sources("*.xaml").Concat(Sources("*.cs")), odd);
        Assert.True(found.Count == 0, "Use the name the rest of the app uses (docs/ui-card-standard.md). Found:\n" + string.Join('\n', found));
    }

    /// <summary>Ctrl+Tab steps through the tabs of every page that has them: the strip is PageTabs, which MainWindow steps through.</summary>
    [Fact]
    public void EveryPagesTabs_StepWithCtrlTab()
    {
        string window = Read("MainWindow.xaml.cs");
        foreach (string page in new[] { "PlayStats", "Activity", "System", "Settings", "About" })
        {
            Assert.Matches(@"x:Name=""PageTabs""[^>]*FocusGroup\.IsGroup=""True""", Read($"Views/{page}View.xaml"));
            Assert.Contains($"{page}Page.PageTabs", window);
        }
    }

    /// <summary>Both searches cover the page, so with either open the window's handler stops before any of the page's own keys.</summary>
    [Fact]
    public void PageKeys_WaitWhileASearchIsOpen()
    {
        string window = Read("MainWindow.xaml.cs");
        int page = window.IndexOf("if (StepsPageTabs(e)) return;", StringComparison.Ordinal);
        foreach (string search in new[] { "if (SearchOverlay.IsOpen)\n", "if (AskPanel.IsOpen)\n" })
        {
            int at = window.Replace("\r\n", "\n").IndexOf(search, StringComparison.Ordinal);
            Assert.True(at > 0 && at < page, $"{search.Trim()} must return before the page's keys are read.");
        }
    }

    /// <summary>
    /// A page's status line (Library, Tools, System, Settings) takes the StatusLine style, so they look alike and a
    /// failure (ShowProblem) shows in the problem colour on every page. Edit Game's footer has its own, which does the same.
    /// </summary>
    [Fact]
    public void StatusLines_UseTheSharedStyle()
    {
        var offenders = Offenders(Sources("*.xaml").Where(f => f.StartsWith("Views/")), new Regex(@"Text=""\{Binding StatusMessage\}"""))
            .Where(line => !line.Contains("StaticResource StatusLine")).ToList();
        Assert.True(offenders.Count == 0, "Give the status line Style=\"{StaticResource StatusLine}\". Found:\n" + string.Join('\n', offenders));
    }

    /// <summary>
    /// The two modes have Playnite's names: Desktop mode (the usual window) and Fullscreen mode (for a TV or a handheld),
    /// not the full-screen Library, couch mode or big screen. A game or a trailer going full screen is another thing and
    /// keeps its words; so do the logs.
    /// </summary>
    [Fact]
    public void Modes_AreCalledDesktopModeAndFullscreenMode()
    {
        var oldNames = new Regex(@"(?i)full[- ]?screen library|(?:show|shows|not|exit|leave) in full screen|(?:exit|leave) full screen|full screen on or off|couch mode|big[- ]screen mode|big picture");
        var files = Sources("*.xaml").Concat(Sources("*.cs")).Concat(Sources("*.md").Where(f => f.StartsWith("Help/")))
            .Append("README.md").Append("site/index.html");
        // Ask's folding table lists the old names as words people type, so they find Fullscreen mode; it never shows them.
        var offenders = Offenders(files, oldNames).Where(line => !line.Contains("LoggingService.") && !line.StartsWith("Services/Ask/AskText.cs")).ToList();
        Assert.True(offenders.Count == 0, "Call the modes Desktop mode and Fullscreen mode. Found:\n" + string.Join('\n', offenders));
    }
}
