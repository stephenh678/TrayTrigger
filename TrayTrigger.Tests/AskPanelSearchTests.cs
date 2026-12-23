using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using TrayTrigger.Services.Ask;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>Smart Search keeps what Search everything has: all its results by group, its right-click menus, and the recent picks.</summary>
public class AskPanelSearchTests
{
    private static AskItem Found(GlobalHitKind kind, string group, string title, object? target = null) => new()
    {
        Key = $"find|{kind}|{title}",
        Title = title,
        Detail = group,
        Tier = AskTier.Find,
        Group = group,
        Score = 1,
        Hit = new GlobalHit(kind, title, group, string.Empty, target ?? title),
    };

    private static AskPanel Panel(FakeAskHost host) => new() { Engine = new AskEngine(host), Settings = host.Settings };

    private static List<Button> Rows(AskPanel panel) =>
        ((StackPanel)panel.FindName("ResultsList")).Children.OfType<Button>().Where(b => b.Content is not string).ToList();

    [Fact]
    public void Typing_ListsEverySearchResult_NotJustFive()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost
            {
                FindLines = _ =>
                [
                    .. Enumerable.Range(1, 5).Select(i => Found(GlobalHitKind.Game, "Games", $"Zork {i}")),
                    Found(GlobalHitKind.MoreGames, "Games", "Show all 7 games matching “zork”"),
                    Found(GlobalHitKind.Tool, "Tools", "Zork Launcher"),
                    Found(GlobalHitKind.Setting, "Settings", "Zork setting"),
                ],
            };
            var panel = Panel(host);
            panel.SetQuery("zork");

            var titles = Rows(panel).Select(r => System.Windows.Automation.AutomationProperties.GetName(r)).ToList();
            Assert.True(titles.Count >= 8, string.Join(" | ", titles));
            Assert.Contains(titles, t => t.StartsWith("Show all 7 games"));
            Assert.Contains(titles, t => t.StartsWith("Zork setting"));
        });
    }

    [Fact]
    public void BothSearches_ShareTheResultMenus()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = new AskPanel();
            var overlay = new GlobalSearchOverlay();
            foreach (string key in new[] { "GameResultMenu", "ToolResultMenu" })
            {
                var mine = ((ContextMenu)panel.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                var search = ((ContextMenu)overlay.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                Assert.Equal(search, mine);
            }
        });
    }

    [Fact]
    public void AResultThatIsNotACardOrATool_HasNoMenu()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost { FindLines = _ => [Found(GlobalHitKind.Game, "Games", "Zork", "zork"), Found(GlobalHitKind.Setting, "Settings", "Zork setting")] };
            var panel = Panel(host);
            panel.SetQuery("zork");
            Assert.All(Rows(panel), r => Assert.Null(r.ContextMenu));
        });
    }

    [Fact]
    public void EmptyBox_ShowsRecent_WithNoneChosenUntilDown()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            bool cleared = false;
            var recent = new List<AskItem> { Found(GlobalHitKind.Setting, "Recent", "Text size"), Found(GlobalHitKind.Setting, "Recent", "Theme") };
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => recent;
            panel.ClearRecent = () => { cleared = true; recent.Clear(); };
            panel.SetQuery(string.Empty);

            Assert.Equal(2, Rows(panel).Count);
            Assert.Equal(-1, panel.SelectedLine);
            Assert.True(panel.BoxKey(Key.Down));
            Assert.Equal(0, panel.SelectedLine);

            var clear = ((StackPanel)panel.FindName("ResultsList")).Children.OfType<Button>().Single(b => b.Content as string == "Clear Recent");
            clear.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(cleared);
            Assert.Empty(Rows(panel));
        });
    }

    [Fact]
    public void Recent_ShowsOnlyBeforeAnythingIsAsked_AndAgainAfterClear()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [Found(GlobalHitKind.Setting, "Recent", "Text size")];
            panel.SetQuery(string.Empty);
            Assert.Single(Rows(panel));

            panel.SetQuery("what version");
            Assert.True(panel.BoxKey(Key.Enter));
            panel.SetQuery(string.Empty);
            Assert.Empty(Rows(panel));
            Assert.Equal(System.Windows.Visibility.Collapsed, ((ScrollViewer)panel.FindName("ResultsScroll")).Visibility);

            var clear = (Button)panel.FindName("ClearButton");
            clear.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Single(Rows(panel));
        });
    }

    [Fact]
    public void EmptyBox_NoRecent_ShowsNothing()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [];
            panel.SetQuery(string.Empty);
            Assert.Empty(Rows(panel));
            Assert.Equal(System.Windows.Visibility.Collapsed, ((ScrollViewer)panel.FindName("ResultsScroll")).Visibility);
        });
    }

    /// <summary>The row's x: in Smart Search's row panel, or the first line of Search everything's.</summary>
    private static Button X(Button row)
    {
        var line = row.Content as DockPanel ?? ((StackPanel)row.Content).Children.OfType<DockPanel>().First();
        return line.Children.OfType<Button>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Remove ", StringComparison.Ordinal));
    }

    [Fact]
    public void RecentX_RemovesJustThatOne_InBothSearches()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            // Smart Search
            var titles = new List<string> { "Text size", "Theme", "Accent" };
            var forgot = new List<string>();
            var panel = Panel(new FakeAskHost());
            panel.Recent = () => [.. titles.Select(t => Found(GlobalHitKind.Setting, "Recent", t))];
            panel.Forget = hit => { forgot.Add(hit.Title); titles.Remove(hit.Title); };
            panel.SetQuery(string.Empty);
            X(Rows(panel)[1]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(["Theme"], forgot);
            Assert.Equal(2, Rows(panel).Count);

            // Delete on the one chosen with ↓
            panel.BoxKey(Key.Down);
            Assert.True(panel.BoxKey(Key.Delete));
            Assert.Equal(["Theme", "Text size"], forgot);
            Assert.Equal(0, panel.SelectedLine);

            // Search everything
            var searchTitles = new List<string> { "Text size", "Theme" };
            var searchForgot = new List<string>();
            var overlay = new GlobalSearchOverlay
            {
                Recent = () => [new GlobalGroup("Recent", [.. searchTitles.Select(t => new GlobalHit(GlobalHitKind.Setting, t, "General", string.Empty, t))])],
                Forget = hit => { searchForgot.Add(hit.Title); searchTitles.Remove(hit.Title); },
            };
            overlay.Open();
            overlay.SetQuery(string.Empty);
            var rows = ((StackPanel)overlay.FindName("ResultsList")).Children.OfType<Button>().Where(b => b.Content is not string).ToList();
            Assert.Equal(2, rows.Count);
            X(rows[0]).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal(["Text size"], searchForgot);
            Assert.Single(((StackPanel)overlay.FindName("ResultsList")).Children.OfType<Button>(), b => b.Content is not string);
        });
    }

    // --- a card waiting for its yes ---

    private static StackPanel Thread(AskPanel panel) => (StackPanel)panel.FindName("Thread");

    private static KeyEventArgs Pressed(System.Windows.Interop.HwndSource on, Key key, bool held)
    {
        var e = new KeyEventArgs(Keyboard.PrimaryDevice, on, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        // KeyEventArgs only says a key is repeating when Windows did: set as the input system sets it.
        if (held) typeof(KeyEventArgs).GetMethod("SetRepeat", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(e, [true]);
        return e;
    }

    [Fact]
    public void AHeldEnter_ShowsTheCard_AndDoesNotSayYesToIt()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            var panel = Panel(host);
            using var window = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("AskPanelSearchTests") { WindowStyle = 0, Width = 400, Height = 600 }) { RootVisual = panel };
            var box = (TextBox)panel.FindName("Box");
            panel.SetQuery("remove doom");
            box.RaiseEvent(Pressed(window, Key.Enter, held: false));
            int cards = Thread(panel).Children.Count;
            Assert.True(cards > 0);

            var again = Pressed(window, Key.Enter, held: true);
            Assert.True(again.IsRepeat);
            box.RaiseEvent(again);
            Assert.True(again.Handled);
            Assert.Equal(cards, Thread(panel).Children.Count);
            Assert.DoesNotContain("removed:doom16", host.Done);

            // A second press of its own is the yes.
            box.RaiseEvent(Pressed(window, Key.Enter, held: false));
            Assert.Contains("removed:doom16", host.Done);
        });
    }

    private static System.Windows.Documents.Hyperlink Action(AskPanel panel, string label) =>
        AskPageReader.Descendants(Thread(panel)).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>())
            .Last(h => new System.Windows.Documents.TextRange(h.ContentStart, h.ContentEnd).Text.StartsWith(label, StringComparison.Ordinal));

    [Fact]
    public void AnotherReplysButton_LetsAWaitingCardGo()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            var panel = Panel(host);
            panel.SetQuery("is doom run as admin");
            panel.BoxKey(Key.Enter);
            panel.SetQuery("remove doom");
            panel.BoxKey(Key.Enter);
            var card = Thread(panel).Children.OfType<Border>().Last();
            Assert.True(card.IsEnabled);

            Action(panel, "Turn On").DoClick();
            Assert.True(host.Game("doom16").Entry.RunAsAdmin);
            Assert.False(card.IsEnabled);
            panel.SetQuery(string.Empty);
            panel.BoxKey(Key.Enter);
            Assert.DoesNotContain("removed:doom16", host.Done);
        });
    }

    private static string LastWords(AskPanel panel) =>
        AskPageReader.Descendants(Thread(panel).Children.OfType<Border>().Last()).OfType<TextBlock>().First().Text;

    [Fact]
    public void AnUndoThatFails_IsNotSaidToHaveWorked()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            var entry = new TrayTrigger.Models.GameEntry { Id = "zork", Name = "Zork" };
            host.GameList.Add(new AskGame
            {
                Named = new AskNamed("zork", "Zork"), Entry = entry, RunningNow = () => false, SuspendedNow = () => false, Settled = () => null,
                Command = _ => new TrayTrigger.ViewModels.RelayCommand(_ => { if (entry.IsHidden) throw new InvalidOperationException("no"); entry.IsHidden = true; }),
            });
            var panel = Panel(host);
            panel.SetQuery("hide zork");
            panel.BoxKey(Key.Enter);
            Assert.True(entry.IsHidden);
            Action(panel, "Undo").DoClick();
            Assert.DoesNotContain("Undone", LastWords(panel));
            Assert.StartsWith("That didn't work", LastWords(panel));
        });
    }

    /// <summary>A switch whose change failed goes back to how the setting is, and can be tried again.</summary>
    [Fact]
    public void ASwitchThatFails_ShowsHowItIs_AndCanBeTriedAgain()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            bool broken = true;
            host.ControlList.Add(new AskControl
            {
                Id = "Settings|Zork|Zork lights", Label = "Zork lights", Card = "Zork", Kind = AskControlKind.Toggle,
                IsOn = () => host.Switches.GetValueOrDefault("zork"), SetOn = v => { if (broken) throw new InvalidOperationException("no"); host.Switches["zork"] = v; },
            });
            var panel = Panel(host);
            panel.SetQuery("zork lights");
            panel.BoxKey(Key.Enter);
            var toggle = AskPageReader.Descendants(Thread(panel)).OfType<CheckBox>().Single();
            void Click()
            {
                toggle.IsChecked = toggle.IsChecked != true;
                toggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, toggle));
            }

            Click();
            Assert.False(toggle.IsChecked);
            Assert.StartsWith("That didn't work", LastWords(panel));
            broken = false;
            Click();
            Assert.True(host.Switches["zork"]);
        });
    }

    /// <summary>A change that finishes after something newer was asked leaves the newer reply its Undo and its Enter.</summary>
    [Fact]
    public void ALateReply_LeavesTheNewerOneItsUndo()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            var applied = new System.Threading.Tasks.TaskCompletionSource();
            host.ControlList.Add(new AskControl
            {
                Id = "System|Zork|Zork lights", Label = "Zork lights", Card = "Zork", Page = "System", Kind = AskControlKind.Toggle,
                IsOn = () => host.Switches.GetValueOrDefault("zork"), SetOn = _ => throw new InvalidOperationException("not at once"), SetOnAsync = v => { host.Switches["zork"] = v; return applied.Task; },
            });
            var panel = Panel(host);
            panel.SetQuery("zork lights on");
            panel.BoxKey(Key.Enter);
            Assert.StartsWith("Turning Zork lights on", LastWords(panel));
            panel.SetQuery("hide doom");
            panel.BoxKey(Key.Enter);
            var undo = (Border)((TextBlock)Action(panel, "Undo").Parent).Parent;

            applied.SetResult();
            Assert.Contains(AskPageReader.Descendants(Thread(panel)).OfType<TextBlock>(), t => t.Text == "Zork lights is now on");
            Assert.Equal(System.Windows.Visibility.Visible, undo.Visibility);
        });
    }

    /// <summary>With a typo fixed, a lower line picked is learned for the fixed words: they are what is asked next time.</summary>
    [Fact]
    public void APickAfterAFixedTypo_IsLearnedForTheFixedWords()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var host = new FakeAskHost();
            host.Settings.AskLearning = true;
            host.AddGame("rdr1", "Red Dead Redemption", steam: true);
            var panel = Panel(host);
            panel.Spell = t => t.Trim() == "favorit red dead" ? "favorite red dead" : null;
            panel.SetQuery("favorit red dead");
            Assert.Equal(2, Rows(panel).Count);
            Rows(panel)[1].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            panel.BoxKey(Key.Enter);
            var learned = Assert.Single(host.Settings.AskLearnedPhrases);
            Assert.Equal("favorite red dead", learned.Text);
        });
    }
}
