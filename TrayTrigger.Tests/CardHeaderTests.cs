using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>One standard for the card headers on the Settings, System and About pages: a title, and a line under it saying what the card covers.</summary>
public class CardHeaderTests
{
    [Fact]
    public void EveryCardTitle_HasALineUnderIt()
    {
        // A title set by Text= is a card's header; the About page's own name (Runs, no Text=) is the page's banner, not a card.
        var title = new Regex(@"<TextBlock\b[^>]*Style=""\{StaticResource CardHeaderTitle\}""[^>]*\bText=""([^""]*)""[^>]*/>\s*(<TextBlock\b[^>]*Style=""\{StaticResource CardHeaderDescription\}"")?");
        // Hardware Specs' cards are the one exception: what's in them (a GPU's name, a drive's free space) says what they are.
        var specCards = new[] { "Graphics", "Processor", "Motherboard", "Memory", "Displays", "Storage", "Network", "Windows &amp; Power" };
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
            foreach (Match m in title.Matches(Read(file)))
                if (!m.Groups[2].Success && !(file == "Views/SystemView.xaml" && specCards.Contains(m.Groups[1].Value)))
                    found.Add($"{file}: {m.Groups[1].Value}");

        Assert.True(found.Count == 0,
            "Give each card header a CardHeaderDescription line right under its title, saying what the card covers. Missing:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Every card on the Settings, System and About pages starts with its header band. A card that opens on plain text, as
    /// Performance Profiles' first card did, reads as a stray note. A card is the PageCard style, or Settings'
    /// own card border (RadiusCard corners on BrushSurface with the card gap); the live tiles and the floating toasts aren't cards.
    /// </summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    [InlineData("Views/AboutView.xaml")]
    [InlineData("Views/PlayStatsView.xaml")]
    [InlineData("Views/ActivityView.xaml")]
    public void EveryPageCard_StartsWithItsHeaderBand(string file)
    {
        var card = new Regex(@"<Border\b(?=[^>]*(?:Style=""\{StaticResource PageCard\}""|CornerRadius=""\{DynamicResource RadiusCard\}""[^>]*Background=""\{DynamicResource BrushSurface\}""[^>]*Margin=""\{StaticResource CardGap\}""))[^>]*>", RegexOptions.Singleline);
        var startsWithBand = new Regex(@"^\s*<(StackPanel|Grid)\b[^>]*>\s*<Border Style=""\{StaticResource CardHeaderBand\}""");
        string text = Read(file);
        var found = new List<string>();
        foreach (Match m in card.Matches(text))
        {
            string after = Regex.Replace(text.Substring(m.Index + m.Length, Math.Min(2500, text.Length - m.Index - m.Length)), "<!--.*?-->", "", RegexOptions.Singleline);
            // Not cards: the loading placeholder (marked a header so the search skips it), and About's banner with the TrayTrigger wordmark.
            if (m.Value.Contains("CardSearch.IsHeader=\"True\"") || after.Contains("<Run Text=\"Tray\"/><Run Text=\"Trigger\""))
                continue;
            if (!startsWithBand.IsMatch(after))
                found.Add($"line {text[..m.Index].Count(c => c == '\n') + 1}");
        }
        Assert.True(found.Count == 0, $"Start each card in {file} with a CardHeaderBand (icon, title, the line under it). Found a card without one at:\n" + string.Join('\n', found));
    }

    /// <summary>The line under a title starts with words, and a Help link only ends it: a line that is only a link reads as the caption.</summary>
    [Fact]
    public void AHeaderLine_IsNotJustALink()
    {
        var line = new Regex(@"<TextBlock Style=""\{StaticResource CardHeaderDescription\}"">\s*<Hyperlink", RegexOptions.Singleline);
        var title = new Regex(@"CardHeaderTitle\}"" Text=""([^""]+)""");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in line.Matches(text))
                found.Add($"{file}: {title.Matches(text[..m.Index]).LastOrDefault()?.Groups[1].Value ?? "?"}");
        }
        Assert.True(found.Count == 0, "Start the line under the title with a sentence; the Help link goes after it. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// On the Settings page a card's Help links live in its header line, never under a setting or in a row of their own: one
    /// place to look for "how does this work". Action links (Open scripts folder, Reset to 100%) stay where they act.
    /// </summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    public void HelpLinks_AreInTheCardHeader(string file)
    {
        string text = Read(file);
        var header = new Regex(@"<TextBlock Style=""\{StaticResource CardHeaderDescription\}""(?:[^>]*/>|>.*?</TextBlock>)", RegexOptions.Singleline);
        var spans = header.Matches(text).Select(m => (m.Index, End: m.Index + m.Length)).ToList();
        var title = new Regex(@"CardHeaderTitle\}"" Text=""([^""]+)""");
        var found = new List<string>();
        // Kept beside what they explain, by the owner's choice: each tweak and profile row's own "Learn more" (its HelpTopicId),
        // and About CPU Cores under the core layout it explains, shown only for a hybrid or 3D V-Cache processor.
        bool BesideItsSetting(int at) => Regex.IsMatch(text.Substring(at, Math.Min(200, text.Length - at)), @"\{Binding HelpTopicId\}|profiles/cpu_affinity");
        foreach (Match m in new Regex(@"InlineHelpLink|HelpCommands\.ShowTopic").Matches(text))
            if (!spans.Any(s => s.Index <= m.Index && m.Index < s.End) && !BesideItsSetting(m.Index))
                found.Add($"line {text[..m.Index].Count(c => c == '\n') + 1} ({title.Matches(text[..m.Index]).LastOrDefault()?.Groups[1].Value})");
        Assert.True(found.Count == 0, "Put the Help link in the card's header line, after its sentence. Found in the card body at:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// On the Settings page link-style text only ever opens Help or a web page, and lives in a card's header line. Anything that
    /// does something (Open Scripts Folder, Reset to 100%, New Script...) is a button, so it doesn't read as one more Help link.
    /// </summary>
    [Fact]
    public void SettingsActions_AreButtons_NotLinks()
    {
        string text = Read("Views/SettingsView.xaml");
        var found = new Regex(@"<Button\b[^>]*HelpLinkButton[^>]*Content=""([^""]+)""").Matches(text).Select(m => m.Groups[1].Value).ToList();
        Assert.True(found.Count == 0, "Make these actions buttons (ModernOutlineButton); link style is for Help links in the header. Found:\n" + string.Join('\n', found));
    }

    /// <summary>Settings' button labels are Title Case ("Open Scripts Folder", "Import Theme..."), small words aside.</summary>
    [Fact]
    public void SettingsButtons_AreTitleCase()
    {
        string[] small = ["a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "as", "at", "by", "with", "from", "amp"];
        var found = new List<string>();
        foreach (Match m in new Regex(@"<Button\b[^>]*\bContent=""([^""{&][^""]*)""").Matches(Read("Views/SettingsView.xaml")))
        {
            var words = Regex.Matches(m.Groups[1].Value, @"[A-Za-z][A-Za-z'%-]*").Select(w => w.Value).ToList();
            if (words.Where((w, i) => char.IsLower(w[0]) && (i == 0 || !small.Contains(w))).Any()) found.Add(m.Groups[1].Value);
        }
        Assert.True(found.Count == 0, "Write button labels in Title Case. Found:\n" + string.Join('\n', found));
        Assert.Equal(("Edit Theme...", "New Theme from This..."), (new ThemeSettingsViewModelLabels().Edit, new ThemeSettingsViewModelLabels().New));
    }

    private sealed class ThemeSettingsViewModelLabels
    {
        private static readonly string Source = Read("ViewModels/ThemeSettingsViewModel.cs");
        public string Edit => Regex.Match(Source, @"EditLabel => CanDelete \? ""([^""]+)""").Groups[1].Value;
        public string New => Regex.Match(Source, @"EditLabel => CanDelete \? ""[^""]+"" : ""([^""]+)""").Groups[1].Value;
    }

    /// <summary>
    /// A note (NoteBar) appears only when something applies: a warning, a problem, what Windows answered, a limit of one row. One that
    /// is always shown is an explanation, and belongs in the grey text or the header line, as the tray icon's drag tip now does.
    /// </summary>
    [Fact]
    public void EveryNote_ShowsOnlyWhenItApplies()
    {
        // Not <views:NoteBar.Link>: that is a property of a note, not a note.
        var note = new Regex(@"<views:NoteBar\b(?!\.)[^>]*>", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
        {
            string text = Read(file);
            foreach (Match m in note.Matches(text))
                if (!m.Value.Contains("Visibility="))
                    found.Add($"{file}: line {text[..m.Index].Count(c => c == '\n') + 1}");
        }
        Assert.True(found.Count == 0, "Give each NoteBar a Visibility condition; an always-on note is an explanation for the grey text. Found:\n" + string.Join('\n', found));
    }

    /// <summary>Sub-headings inside a card are Title Case, not capitals ("What It Lists", not "WHAT IT LISTS").</summary>
    [Fact]
    public void SubHeadings_AreTitleCase()
    {
        var sub = new Regex(@"CardSubLabel\}"" Text=""([^""]+)""");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
            foreach (Match m in sub.Matches(Read(file)))
                if (m.Groups[1].Value.Any(char.IsLetter) && m.Groups[1].Value == m.Groups[1].Value.ToUpperInvariant())
                    found.Add($"{file}: {m.Groups[1].Value}");
        Assert.True(found.Count == 0, "Write sub-headings in Title Case. Found in capitals:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Setting labels and checkboxes on the Settings page are sentence case, like "Start with Windows": a capital only for the
    /// first word, a name (Steam, Windows, Tools, the Library) or a badge's own text (HIDDEN tag).
    /// </summary>
    [Fact]
    public void SettingsLabels_AreSentenceCase()
    {
        string[] names = ["Windows", "TrayTrigger", "Steam", "SteamGridDB", "RAWG", "NVIDIA", "DLSS", "Tools", "Library", "Recent", "Favorites",
                          "AppData", "LocalAppData", "UAC", "GPU", "PlayStation", "Xbox", "Fullscreen", "Desktop" /* the modes' names */,
                          "Smart", "Search" /* Smart Search and Search everything, the features' names */];
        var label = new Regex(@"<CheckBox\b[^>]*\bContent=""([^""{]+)""|<TextBlock\b[^>]*Style=""\{StaticResource (?:CardLabel|StrongText|FieldLabel)\}""[^>]*\bText=""([^""{]+)""");
        var found = new List<string>();
        foreach (Match m in label.Matches(Read("Views/SettingsView.xaml")))
        {
            string value = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            // A launcher's row is labelled with the launcher's own name.
            if (LauncherNames.Contains(value)) continue;
            var words = Regex.Matches(value, @"[A-Za-z][A-Za-z'-]*").Select(w => w.Value).Skip(1);
            if (words.Any(w => char.IsUpper(w[0]) && w != w.ToUpperInvariant() && !names.Contains(w.TrimStart('%'))))
                found.Add(value);
        }
        Assert.True(found.Count == 0, "Write setting labels and checkboxes in sentence case. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// A checkbox anywhere in the app (Edit Game, Edit Tool, System, the theme editor) is sentence case too: "Run as
    /// administrator", "Hide window". A capital only for the first word, a name, or a command the label names.
    /// </summary>
    [Fact]
    public void EveryCheckBox_IsSentenceCase()
    {
        string[] names = ["Windows", "TrayTrigger", "Steam", "SteamGridDB", "RAWG", "NVIDIA", "DLSS", "Tools", "Library", "Recent", "Favorites",
                          "UAC", "GPU", "Settings", "Local", "Override" /* DLSS Override, the feature's name */,
                          "Fullscreen", "Desktop" /* Fullscreen mode and Desktop mode, the modes' names */,
                          "Smart", "Search" /* Smart Search and Search everything, the features' names */];
        // Labels that name the buttons they go with, in those buttons' own words.
        string[] namingCommands = ["Create a System Restore point before Apply Performance Preset or Put Back Preset"];
        var checkBox = new Regex(@"<CheckBox\b[^>]*\bContent=""([^""{]+)""", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
            foreach (Match m in checkBox.Matches(Read(file)))
            {
                string value = m.Groups[1].Value.Replace("_", string.Empty);
                if (namingCommands.Contains(value)) continue;
                var words = Regex.Matches(value, @"[A-Za-z][A-Za-z'-]*").Select(w => w.Value).Skip(1);
                if (words.Any(w => char.IsUpper(w[0]) && w != w.ToUpperInvariant() && !names.Contains(w)))
                    found.Add($"{file}: {value}");
            }
        Assert.True(found.Count == 0, "Write checkboxes in sentence case. Found:\n" + string.Join('\n', found));
    }

    private static readonly string[] LauncherNames =
        ["Steam", "GOG Galaxy", "EA app", "Epic Games", "Ubisoft Connect", "Xbox / PC Game Pass", "Battle.net", "Rockstar Games Launcher", "Amazon Games", "itch.io"];

    /// <summary>
    /// Launcher Integrations is one row per launcher, like the tweak rows: the launcher's name, its description and an On/Off switch.
    /// Not "Enable X library integration" checkboxes, which repeated the same words ten times and made the card a wall of text.
    /// </summary>
    [Fact]
    public void LauncherIntegrations_AreOneRowPerLauncher_WithASwitch()
    {
        string text = Read("Views/SettingsView.xaml");
        foreach (string name in LauncherNames)
            Assert.Contains($"<TextBlock Style=\"{{StaticResource StrongText}}\" Text=\"{name}\"/>", text);
        Assert.Equal(LauncherNames.Length, Regex.Matches(text, @"Style=""\{StaticResource SettingSwitch\}"" IsChecked=""\{Binding \w+IntegrationEnabled\}""").Count);
        Assert.DoesNotContain("library integration\"", text);
    }

    /// <summary>
    /// A sub-heading inside a card (CardSubLabel) says what its part is for: a short "·  explanation" beside it, or a
    /// muted line right under it when it needs more. A bare "WHAT IT LISTS" left the reader guessing.
    /// </summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    public void ASubHeading_SaysWhatItsPartIsFor(string file)
    {
        var sub = new Regex(@"<TextBlock Style=""\{StaticResource CardSubLabel\}"" Text=""([^""]+)""[^>]*/>(\s*(?:<!--.*?-->\s*)*)(<TextBlock\b[^>]*>)?", RegexOptions.Singleline);
        var found = new List<string>();
        foreach (Match m in sub.Matches(Read(file)))
        {
            string next = m.Groups[3].Value;
            bool explained = next.Contains("Text=\"·") || next.Contains("BrushTextMuted") || next.Contains("{StaticResource HintText}");
            if (!explained) found.Add(m.Groups[1].Value);
        }
        Assert.True(found.Count == 0, $"Give each sub-heading in {file} a short '·  explanation' beside it or a muted line under it. Missing:\n" + string.Join('\n', found));
    }

    /// <summary>No box inside a card: a list or a row belongs to the card, indented under what owns it (Steam's libraries, the debug log).</summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    public void NoBoxInsideACard(string file)
    {
        var box = new Regex(@"<Border\b(?=[^>]*Background=""\{DynamicResource BrushDialogCard\}"")(?=[^>]*CornerRadius=""\{DynamicResource RadiusControl\}"")[^>]*>");
        string text = Read(file);
        // The page's tab strip has the same look, and isn't in a card.
        var found = box.Matches(text).Where(m => !m.Value.Contains("TabStripHeight"))
            .Select(m => $"line {text[..m.Index].Count(c => c == '\n') + 1}").ToList();
        Assert.True(found.Count == 0, $"A card in {file} has a box inside it; put its content in the card itself. Found at:\n" + string.Join('\n', found));
    }

    /// <summary>A card's buttons sit beside what they act on (the 2.0.0 redesign), never in its header band.</summary>
    [Fact]
    public void NoButtonsInACardHeader()
    {
        var band = new Regex(@"<Border Style=""\{StaticResource CardHeaderBand\}"">(.*?)</Border>", RegexOptions.Singleline);
        var title = new Regex(@"CardHeaderTitle\}"" Text=""([^""]+)""");
        var found = new List<string>();
        foreach (string file in Sources("*.xaml"))
            foreach (Match m in band.Matches(Read(file)))
                if (Regex.IsMatch(m.Groups[1].Value, @"<(Button|ToggleButton|CheckBox|ComboBox)\b"))
                    found.Add($"{file}: {(title.Match(m.Groups[1].Value) is { Success: true } t ? t.Groups[1].Value : "?")}");
        Assert.True(found.Count == 0, "Put a card's buttons in its body, beside what they act on, not in the header band. Found:\n" + string.Join('\n', found));
    }

    /// <summary>
    /// Settings and System &amp; Performance have one card look: the header band. The older bold CardTitle with no band is how
    /// Reset Settings, the hardware cards, Stutter Check and the Performance Preset came to look out of place.
    /// (Edit Game and the About page's feature list use CardTitle on purpose.)
    /// </summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    public void PageCards_UseTheHeaderBand_NotTheOldTitle(string file)
    {
        var old = new Regex(@"Style=""\{StaticResource CardTitle\}""[^>]*\bText=""([^""]*)""");
        var found = old.Matches(Read(file)).Select(m => m.Groups[1].Value).ToList();
        Assert.True(found.Count == 0, $"Use CardHeaderBand with CardHeaderTitle and CardHeaderDescription for a card in {file}. Found:\n" + string.Join('\n', found));
    }
}
