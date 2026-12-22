using System.Text.RegularExpressions;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>Turning checks off on the PC Checks tab: in place, remembered, not counted, and back at once.</summary>
public class CheckCardTests
{
    private readonly List<string> _off = [];
    private int _saves, _runs;

    private CheckCardViewModel Card() => new("Gaming Check", GamingCheckService.Checks, () => _off, () => _saves++,
        new RelayCommand(() => { }), () => _runs++, _ => { }, () => { }, () => { });

    private StutterCheckReport Run() => GamingCheckService.Run(new GamingCheckInputs
    {
        SecureBootOn = false, RestartWaiting = false, Connection = ConnectionKind.Wired, ActiveAntivirus = [], TurnedOff = _off.ToHashSet(),
    });

    [Fact]
    public void ClickingALine_TurnsItGreyInPlace_AndAgain_BringsItBack()
    {
        var card = Card();
        card.Show(Run());
        Assert.Equal(["antivirus", "restart_waiting", "connection"], card.Lines.Select(l => l.Id));
        Assert.Equal("3/4", card.RingText);

        var line = card.Lines[1];
        line.ToggleCheckCommand.Execute(null);
        Assert.Same(line, card.Lines[1]);
        Assert.Equal("Windows waiting to restart: not checked", line.Text);
        Assert.Equal(("—", "Click to check this again"), (line.Mark, line.ToolTip));
        Assert.Equal("2/3", card.RingText);
        Assert.Equal(["restart_waiting"], _off);
        Assert.Equal(1, _saves);

        line.ToggleCheckCommand.Execute(null);
        Assert.Equal("No Windows restart is waiting", line.Text);
        Assert.Equal("3/4", card.RingText);
        Assert.Empty(_off);
        Assert.Equal(0, _runs); // the last run's answer is still here
    }

    [Fact]
    public void DontCheck_MovesTheRowToTheEndOfTheList_AndAClickBringsItBack()
    {
        var card = Card();
        card.Show(Run());
        Assert.Single(card.Rows).DontCheckCommand.Execute(null);
        Assert.Empty(card.Rows);
        Assert.Equal("Secure Boot: not checked", card.Lines[^1].Text);
        Assert.Equal("Every check is fine", card.FineHeading);

        card.Lines[^1].ToggleCheckCommand.Execute(null);
        Assert.Equal("Secure Boot is off", Assert.Single(card.Rows).Title);
        Assert.Equal(3, card.Lines.Count);
    }

    [Fact]
    public void ACheckTheLastRunSkipped_IsRunWhenTurnedOn()
    {
        _off.Add("secure_boot");
        var card = Card();
        card.Show(Run());
        Assert.Empty(card.Rows);
        card.Lines.Single(l => l.Id == "secure_boot").ToggleCheckCommand.Execute(null);
        Assert.Equal(1, _runs);
        Assert.Contains(card.Lines, l => l.Id == "secure_boot"); // stays until the answer is in
        card.Show(Run());
        Assert.Equal("secure_boot", Assert.Single(card.Rows).Item.Id);
        Assert.DoesNotContain(card.Lines, l => l.Id == "secure_boot");
    }

    [Fact]
    public void ChecksTurnedBackOnBySettingsReset_AskForARun()
    {
        _off.Add("secure_boot");
        var card = Card();
        card.Show(Run());
        Assert.False(card.LastRunSkippedACheckNowOn);
        _off.Clear(); // Settings' Reset to Defaults
        card.Refresh();
        Assert.True(card.LastRunSkippedACheckNowOn);
        card.Show(Run());
        Assert.False(card.LastRunSkippedACheckNowOn);
    }

    [Fact]
    public void ACheckTurnedOffWhileARunWasGoing_IsLeftOutOfIt()
    {
        var card = Card();
        var started = Run();
        _off.Add("connection");
        card.Show(started);
        Assert.DoesNotContain(card.Report!.Items, i => i.Id == "connection");
        Assert.Equal("Wi-Fi and VPN: not checked", card.Lines.Single(l => l.Id == "connection").Text);
    }

    [Fact]
    public void TheFootnote_SaysHowToTurnACheckOff_AndNamesOnlyTheButtonsOnScreen()
    {
        Assert.Equal("Click a check to stop checking it, or to check it again. Results are included in Copy Diagnostic Info.", CheckCardViewModel.FootnoteText(false, false));
        Assert.DoesNotContain("Fix it", CheckCardViewModel.FootnoteText(false, true));
        Assert.Contains("Here's how", CheckCardViewModel.FootnoteText(false, true));
        Assert.Contains("Fix it", CheckCardViewModel.FootnoteText(true, false));
        Assert.DoesNotContain("Here's how", CheckCardViewModel.FootnoteText(true, false));
        Assert.StartsWith("Also. Click", CheckCardViewModel.FootnoteText(false, false, "Also."));
    }
}

/// <summary>Stutter Check and Gaming Check are the same card over different checks. The page writes it twice (Smart Search reads a card's buttons there), so this holds the two alike.</summary>
public class CheckCardGuardTests
{
    [Fact]
    public void TheTwoCards_AreTheSameXaml_ButForTheirWords()
    {
        string page = Read("Views/SystemView.xaml").Replace("\r\n", "\n");
        string Card(string name)
        {
            int start = page.IndexOf($"<StackPanel DataContext=\"{{Binding {name}}}\">", StringComparison.Ordinal);
            Assert.True(start > 0, name);
            int end = page.IndexOf("{Binding Footnote}", start, StringComparison.Ordinal);
            string card = Regex.Replace(page[start..end], "<!--.*?-->", "", RegexOptions.Singleline);
            card = Regex.Replace(card, "<TextBlock Style=\"\\{StaticResource CardHeaderIcon\\}\" Text=\"[^\"]*\"/>", "ICON");
            card = Regex.Replace(card, "<Run Text=\"[^\"]*\"/>", "DESCRIPTION");
            return card.Replace("StutterCard", "Card").Replace("GamingCard", "Card").Replace("Stutter Check", "Check").Replace("Gaming Check", "Check")
                .Replace("stutter_check", "check").Replace("gaming_check", "check");
        }
        Assert.Equal(Card("StutterCard"), Card("GamingCard"));
    }
}
