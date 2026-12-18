using System.Text.RegularExpressions;
using TrayTrigger.ViewModels;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// The rule for links inside the app: a link that points at a setting lands on that setting. It switches to
/// the page and tab, scrolls to the card or row and outlines it, as choosing it in Search everything does. A
/// link that stops at the top of a tab leaves the person to hunt for what it promised. These guards keep each
/// kind of link to the rule: the jumps from About and the keys reminder (Settings cards), the "Your setup"
/// links and the hotkey list (Edit Game fields), and the tool hotkey.
/// </summary>
public class LinksLandOnTheSettingTests
{
    [Theory]
    [InlineData(MainViewModel.HotkeysCardTitle)]
    [InlineData(MainViewModel.DiagnosticsCardTitle)]
    [InlineData(MainViewModel.ArtSourcesCardTitle)]
    [InlineData(MainViewModel.UpdatesCardTitle)]
    [InlineData(MainViewModel.LauncherIntegrationsCardTitle)]
    [InlineData(MainViewModel.ToolsCardTitle)]
    [InlineData(MainViewModel.ScriptsCardTitle)]
    public void ASettingsCardAJumpLooksFor_IsHeadedWithThatTitle(string title)
    {
        string heading = title.Replace("&", "&amp;");
        Assert.Contains($"<TextBlock Style=\"{{StaticResource CardHeaderTitle}}\" Text=\"{heading}\"", Read("Views/SettingsView.xaml"));
    }

    [Theory]
    [InlineData(MainViewModel.PerformancePresetCardTitle)]
    [InlineData(MainViewModel.NewGameProfileCardTitle)]
    public void ASystemCardAJumpLooksFor_IsHeadedWithThatTitle(string title)
    {
        Assert.Contains($"<TextBlock Style=\"{{StaticResource CardHeaderTitle}}\" Text=\"{title}\"", Read("Views/SystemView.xaml"));
    }

    [Fact]
    public void EveryJumpToASettingsTab_AlsoShowsACard()
    {
        string source = Read("ViewModels/MainViewModel.cs") + Read("ViewModels/MainViewModel.ThisInstall.cs");
        // The page reset puts Settings back on its first tab; any other tab set from code is a jump.
        int reset = source.IndexOf("private void ResetPageOnLeave", StringComparison.Ordinal);
        Assert.True(reset >= 0, "ResetPageOnLeave moved: update this test.");
        source = source.Remove(reset, source.IndexOf("\n    }", reset, StringComparison.Ordinal) - reset);
        int jumps = Regex.Matches(source, @"SettingsVM\.SelectedTab = SettingsCategoryTab\.\w+;").Count;
        int jumpsThatShowACard = Regex.Matches(source,
            @"SettingsVM\.SelectedTab = SettingsCategoryTab\.\w+;[^}]*?ShowSettingsCardRequested\?\.Invoke\(\w+CardTitle\)").Count;

        Assert.True(jumps > 0);
        Assert.Equal(jumps, jumpsThatShowACard);
    }

    [Fact]
    public void TheAboutLinks_ShowTheSetting_NotJustTheTab()
    {
        string about = Read("Views/AboutView.xaml");
        // This Install: each figure opens the card that changes it.
        foreach (var command in new[] { "ShowUpdateSettingsCommand", "ShowSystemTweaksCommand", "ShowGameProfilesCommand",
                                        "ShowLauncherSettingsCommand", "ShowToolSettingsCommand", "ShowScriptSettingsCommand" })
            Assert.Contains($"Command=\"{{Binding {command}}}\"", about);
    }

    [Fact]
    public void TheYourSetupLinks_NameTheCardTheyEdit_AndEachCardIsNamedInTheEditor()
    {
        Assert.DoesNotContain("GameEditSection.", Read("ViewModels/GameSetupSummary.cs"));
        Assert.Contains("CommandParameter=\"{Binding Field}\"", Read("Views/GameDetailsDialog.xaml"));

        string panel = Read("Views/GameEditPanel.xaml");
        foreach (var field in new[]
                 {
                     GameEditViewModel.EditField.RunOptionsCard, GameEditViewModel.EditField.ProfileCard,
                     GameEditViewModel.EditField.DlssCard, GameEditViewModel.EditField.DisplayCard,
                     GameEditViewModel.EditField.ScriptsCard, GameEditViewModel.EditField.LaunchHotkey,
                 })
        {
            // The hotkey is a row (LaunchHotkeyRow); the others are cards named as the field is.
            string name = field == GameEditViewModel.EditField.LaunchHotkey ? "LaunchHotkeyRow" : field.ToString();
            Assert.Contains($"x:Name=\"{name}\"", panel);
        }
    }

    [Fact]
    public void TheHotkeyList_OpensTheEditorAtTheHotkey_ForGamesAndTools()
    {
        string main = Read("ViewModels/MainViewModel.cs");
        Assert.Contains("Library.ShowGameHotkey(g)", main);
        Assert.Contains("Tools.Edit(t, showHotkey: true)", main);
        Assert.Contains("FieldHighlight.Show(ToolHotkeyRow)", Read("Views/ToolEditDialog.xaml.cs"));
    }

    /// <summary>
    /// Smart Search's "Show setting" for a setting lands on it as Search everything does: every Show the page reader gives a
    /// setting goes through GoToElement or ShowRow (which outline it), never only a page or tab switch. The Performance
    /// Profiles' switches once only opened their tab, and the tweak rows once looked for their row before their tab was shown
    /// (it isn't built until then), landing on Hardware Specs. Checked in the real window by --screenshot-ask with "+show",
    /// which starts each Show from tabs the setting isn't on, tweak rows first.
    /// </summary>
    [Fact]
    public void SmartSearchShowIt_OutlinesTheSetting()
    {
        string source = Read("MainWindow.Ask.cs");
        int start = source.IndexOf("internal static class AskPageReader", StringComparison.Ordinal);
        int end = source.IndexOf("private static void ShowRow", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "AskPageReader or ShowRow moved: update this test.");
        string reader = source[start..end].Replace("\r\n", "\n");
        var shows = Regex.Matches(reader, @"Show = ([^\n]*)");
        Assert.NotEmpty(shows);
        foreach (Match show in shows)
        {
            // A lambda over several lines: its body, up to the brace that closes it.
            string body = show.Groups[1].Value.Trim() == "() =>" ? Block(reader, show.Index) : show.Groups[1].Value;
            if (Regex.IsMatch(body, @"^\s*show\b")) continue; // the tweak rows' shared Action, checked below
            // ShowLater outlines a page bar's control (Add Game, Clear History) once its page is on screen.
            Assert.True(body.Contains("GoToElement", StringComparison.Ordinal) || body.Contains("ShowRow(", StringComparison.Ordinal)
                || body.Contains("ShowLater(", StringComparison.Ordinal),
                "A setting's Show it only switches page: " + body.Trim()[..Math.Min(120, body.Trim().Length)]);
        }
        // A tweak's row is only built once its tab is shown: the tab is switched first, then the row looked for.
        string tweaks = source[start..end].Replace("\r\n", "\n");
        int at = tweaks.IndexOf("Action show = () =>", StringComparison.Ordinal);
        Assert.True(at >= 0, "The tweak rows' Show moved: update this test.");
        string tweakShow = Block(tweaks, at);
        int tab = tweakShow.IndexOf("CurrentSubSection = SystemSubSection.PerformanceTweaks", StringComparison.Ordinal);
        int row = tweakShow.IndexOf("ShowRow(", StringComparison.Ordinal);
        Assert.True(tab >= 0 && row > tab, "A tweak's Show looks for its row before switching to Performance Tweaks: " + tweakShow.Trim());
    }

    /// <summary>The text from <paramref name="from"/> to the brace that closes the first block after it.</summary>
    private static string Block(string text, int from)
    {
        int open = text.IndexOf('{', from), depth = 0;
        Assert.True(open >= 0, "A multi-line Show has no block.");
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[from..(i + 1)];
        }
        return text[from..];
    }

    /// <summary>
    /// Smart Search reads every kind of setting the Settings page has: the Text size slider and the Font list (every installed
    /// font, past the usual 40-choice limit) were once left out, so "text size 115", one of its own examples, did nothing.
    /// </summary>
    [Fact]
    public void SmartSearch_ReadsSlidersAndTheFontList()
    {
        string source = Read("MainWindow.Ask.cs");
        Assert.Contains("Slider slider => Scale(slider, page, title)", source);
        Assert.Contains("combo.Items.Count > 40 && combo.Items.Cast<object>().Any(i => i is not string)", source);
        string settings = Read("Views/SettingsView.xaml");
        Assert.Contains("AutomationProperties.Name=\"Text size, in percent\"", settings);
        Assert.Contains("<ComboBox AutomationProperties.Name=\"Font\" ItemsSource=\"{Binding Appearance.Fonts}\"", settings);
    }
}
